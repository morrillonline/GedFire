using GedCore.Validate;

namespace GedCore.Apply;

/// <summary>
/// Mutable state threaded through op application: the live document, signed
/// record-count deltas (record creation and deletion are conditional in
/// dialect v2, so deltas are counted as they happen), a mutation counter
/// driving the all-no-op short-circuit, and the deferred back-link maps.
/// </summary>
internal sealed class ApplyState(GedDocument doc)
{
    public GedDocument Doc { get; } = doc;

    /// <summary>Signed record-count deltas by record type (INDI/FAM/SOUR).</summary>
    public Dictionary<string, int> Deltas { get; } = new(StringComparer.Ordinal);

    /// <summary>Count of actual tree mutations; zero means the file is not rewritten.</summary>
    public int Mutations { get; private set; }

    /// <summary>Xrefs of SOUR records this run created, for the post-apply orphan-source
    /// check in <see cref="ChangesetApplier"/> — a defense-in-depth backstop behind the
    /// newSources[] citation filtering, in case some other path creates an uncited one.</summary>
    public HashSet<string> CreatedSourceXrefs { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Level-0 records touched by this run's mutations, for the post-apply
    /// CHAN (change date) stamping phase (Subproject F). A record is touched
    /// only when it survives in place — a record removed outright has no
    /// CHAN left to stamp, so <see cref="RemoveRecord"/> does not touch.
    /// </summary>
    public HashSet<GedRecord> TouchedRoots { get; } = [];

    /// <summary>Injectable clock for CHAN stamping; defaults to the real time, fixed for tests.</summary>
    public DateTime UtcNow { get; init; } = DateTime.UtcNow;

    /// <summary>
    /// Warning diagnostics raised by ops during apply (e.g. GEN201 specificity
    /// loss), merged into <see cref="ChangesetApplier"/>'s new-diagnostics diff.
    /// Advisory only: never blocks the run.
    /// </summary>
    public List<GedDiagnostic> Advisories { get; } = [];

    /// <summary>Mark the level-0 record containing <paramref name="node"/> as touched this run.</summary>
    public void Touch(GedRecord node)
    {
        var root = node;
        while (root.Parent is not null) root = root.Parent;
        TouchedRoots.Add(root);
    }

    /// <summary>INDI xref → FAM xrefs needing a FAMS back-link.</summary>
    public Dictionary<string, List<string>> PendingFams { get; } = [];

    /// <summary>INDI xref → FAM xrefs needing a FAMC back-link.</summary>
    public Dictionary<string, List<string>> PendingFamc { get; } = [];

    /// <summary>Person xref → the citations biography note ops added to that person's notes this run, in order.</summary>
    public Dictionary<string, List<BiographyCitation>> BiographyCitationsAdded { get; } = new(StringComparer.Ordinal);

    public void AddBiographyCitations(string person, IEnumerable<BiographyCitation> citations)
    {
        if (!BiographyCitationsAdded.TryGetValue(person, out var list)) BiographyCitationsAdded[person] = list = [];
        list.AddRange(citations);
    }

    /// <summary>Person xref → the text of each note a biography note op wrote this run, in order.</summary>
    public Dictionary<string, List<string>> BiographyTextsWritten { get; } = new(StringComparer.Ordinal);

    public void AddBiographyText(string person, string text)
    {
        if (!BiographyTextsWritten.TryGetValue(person, out var list)) BiographyTextsWritten[person] = list = [];
        list.Add(text);
    }

    /// <summary>
    /// Sources whose citations ops removed and asked to delete once nothing cites them. They are judged only after every
    /// op has applied, because a later op of the run may cite one again.
    /// </summary>
    public List<string> SourcesToDeleteIfUncited { get; } = [];

    /// <summary>
    /// Shared notes whose pointer an op removed, each with whether the sources it cites go too. They are judged only
    /// after every op has applied, because another record may still point to one.
    /// </summary>
    public List<(string Xref, bool DeleteUncitedSources)> SharedNotesToDeleteIfUnused { get; } = [];

    /// <summary>
    /// SOUR citation node → the field values (PAGE/DATA.TEXT/QUAY) written to
    /// it so far in this run. One citation per source per structure holds by
    /// construction, so two ops that both cite the same source on the same
    /// structure (e.g. a father-only and a mother-only "Parents" extract both
    /// cited on one FAM record) land on the same node; without this guard the
    /// second op's <see cref="NodeBuilder.UpsertCitation"/> would silently
    /// overwrite the first op's DATA.TEXT. Spans the whole run, not one item,
    /// because relationship provenance for father and mother is composed as
    /// two separate items against the same family.
    /// </summary>
    private readonly Dictionary<GedRecord, Dictionary<string, string>> _citationFieldWrites = new();

    public void BeginItem(int number = 0)
    {
        ItemSourceRedirects.Clear();
        CurrentItem = number;
    }

    /// <summary>The number of the item whose ops are being applied; 0 for the newSources ops.</summary>
    public int CurrentItem { get; private set; }

    /// <summary>The op being applied, so the journal can name the op behind each write.</summary>
    public ChangeOp? CurrentOp { get; set; }

    public ApplyJournal Journal { get; } = new();

    public void FactWritten(JournaledFact fact) => Journal.Facts.Add(fact);

    /// <summary>Journals a partner or child link a relationship op added, with the op's citations of the family.</summary>
    public void LinkAdded(GedRecord family, string tag, string person)
    {
        var citations = CurrentOp switch
        {
            CreateOrUpdateSpouseOp spouse => spouse.FamilyCitations,
            CreateOrUpdateChildOp child => child.FamilyCitations,
            CreateOrUpdateParentOp parent => parent.FamilyCitations,
            _ => null,
        };
        if (citations is not null)
            Journal.Links.Add(new JournaledLink(CurrentItem, CurrentOp!, family.Xref!, tag, person, ResolveCitations(citations)));
    }

    /// <summary>Original source xref → the copy (or exact match) standing in for it during the current item.</summary>
    public Dictionary<string, string> ItemSourceRedirects { get; } = new(StringComparer.Ordinal);

    /// <summary>Original source xref → the copy (or exact match) used in its place, for every item of the run.</summary>
    public Dictionary<string, string> CopiedSources { get; } = new(StringComparer.Ordinal);

    public void RedirectSource(string original, string replacement)
    {
        ItemSourceRedirects[original] = replacement;
        CopiedSources[original] = replacement;
    }

    /// <summary>
    /// Record a citation field write and reject a conflicting one: if a prior
    /// op this run already wrote a different value to the same field of the
    /// same citation node, throw so the run fails cleanly with the file
    /// untouched rather than silently discarding the earlier attestation. The
    /// composer must combine the two attestations into one citation.
    /// </summary>
    public void RecordCitationField(GedRecord citation, string source, string field, string value)
    {
        if (!_citationFieldWrites.TryGetValue(citation, out var fields))
            _citationFieldWrites[citation] = fields = new(StringComparer.Ordinal);
        if (fields.TryGetValue(field, out var prior) && prior != value)
            throw new InvalidOperationException(
                $"citation {source}: {field} written twice with different values in one " +
                $"changeset ('{prior}' vs '{value}') — the same source cited on one structure " +
                "is a single citation; combine the attestations into one citation's text");
        fields[field] = value;
    }

    public void Mutated() => Mutations++;

    /// <summary>Web addresses retitled and not yet reported, each with the log fragment.</summary>
    public Dictionary<string, string> RetitledLinks { get; } = new(StringComparer.Ordinal);

    /// <summary>Web media objects a citation linked, or came to link, in this run; each goes when nothing links it.</summary>
    public HashSet<string> CitationLinkCandidates { get; } = new(StringComparer.Ordinal);

    private void Bump(string tag, int delta)
    {
        int value = Deltas.GetValueOrDefault(tag) + delta;
        if (value == 0) Deltas.Remove(tag);
        else Deltas[tag] = value;
    }

    public void AddRecord(string tag, GedRecord rec)
    {
        NodeBuilder.InsertAfterLastOfKind(Doc, tag, rec);
        Bump(tag, +1);
        Mutated();
        Touch(rec);   // newly created level-0 record
        if (tag == "SOUR" && rec.Xref is not null) CreatedSourceXrefs.Add(rec.Xref);
        Doc.RebuildXrefIndex();   // later ops in this run can resolve it
    }

    /// <summary>Each duplicate this run folded into a survivor, in order.</summary>
    public List<(string Survivor, string Duplicate)> Merges { get; } = [];

    public void Merged(string survivor, string duplicate) => Merges.Add((survivor, duplicate));

    public void RemoveRecord(GedRecord rec)
    {
        Doc.MutableRecords.Remove(rec);
        Bump(rec.Tag, -1);
        Mutated();
        Doc.RebuildXrefIndex();
    }

    public void PendFams(string indiXref, string famXref) => Pend(PendingFams, indiXref, famXref);
    public void PendFamc(string indiXref, string famXref) => Pend(PendingFamc, indiXref, famXref);

    private static void Pend(Dictionary<string, List<string>> map, string indiXref, string famXref)
    {
        if (!map.TryGetValue(indiXref, out var fams)) map[indiXref] = fams = [];
        if (!fams.Contains(famXref)) fams.Add(famXref);
    }

    // -------------------------------------------------------------------
    // Placeholder minting: new-record identity is minted and committed by
    // one locked apply invocation.
    // -------------------------------------------------------------------

    /// <summary>Placeholder token → real minted xref, reported on a successful
    /// committing result (<see cref="ApplyResult.MintedXrefs"/>).</summary>
    public Dictionary<string, string> MintedXrefs { get; } = new(StringComparer.Ordinal);

    static readonly Dictionary<string, string> TagByPrefix = new(StringComparer.Ordinal)
    { ["I"] = "INDI", ["F"] = "FAM", ["S"] = "SOUR", ["M"] = "OBJE", ["R"] = "REPO", ["U"] = "SUBM", ["N"] = "SNOTE" };

    /// <summary>
    /// Substitute a placeholder for the real xref minted for it earlier in
    /// this run. Returns <paramref name="xref"/> unchanged when it is not a
    /// placeholder, or is a placeholder not yet minted (meaning the caller
    /// is the one that must mint it now — see <see cref="MintXref"/>).
    /// </summary>
    public string Resolve(string xref) =>
        Placeholder.IsPlaceholder(xref) && MintedXrefs.TryGetValue(xref, out var real) ? real : xref;

    /// <summary>Null-preserving form of <see cref="Resolve(string)"/>, for the several optional xref fields (Family, Husb/Wife, media Xref).</summary>
    public string? ResolveOptional(string? xref) => xref is null ? null : Resolve(xref);

    /// <summary>
    /// The creation-site counterpart to <see cref="Resolve(string)"/>: when
    /// <paramref name="xrefOrPlaceholder"/> is still placeholder-shaped (not
    /// yet minted), mint its real identity now and return it; otherwise
    /// (already resolved to a real xref, or never a placeholder at all)
    /// return it unchanged. Every op that creates a record — a person,
    /// family, source, or explicit-xref media object — funnels its own
    /// identity through this one call.
    /// </summary>
    public string MintIfPlaceholder(string prefix, string xrefOrPlaceholder) =>
        Placeholder.IsPlaceholder(xrefOrPlaceholder) ? MintXref(prefix, xrefOrPlaceholder) : xrefOrPlaceholder;

    /// <summary>
    /// Mint the next free real xref of the given prefix ("I"/"F"/"S"/"M") for
    /// <paramref name="placeholder"/> and record the mapping. The one
    /// collision this can't statically rule out — a document that already
    /// contains a real record whose literal xref happens to match
    /// @New&lt;token&gt;@ — is checked here and fails loudly rather than
    /// silently colliding.
    /// </summary>
    public string MintXref(string prefix, string placeholder)
    {
        if (Doc.ByXref.ContainsKey(placeholder))
            throw new InvalidOperationException(
                $"{placeholder} is a reserved placeholder shape, but the document already contains a real " +
                "record with that literal xref — a document health problem to fix at the source before this " +
                "changeset can mint a new identity for it");

        // A prefix with no record type of its own numbers against every record.
        string? tag = TagByPrefix.GetValueOrDefault(prefix);
        string real = XrefMinter.MintNext(Doc.Records.Where(r => tag is null || r.Tag == tag).Select(r => r.Xref ?? ""), prefix);
        MintedXrefs[placeholder] = real;
        return real;
    }

    /// <summary>
    /// Resolve a PersonRef's own xref (if already minted) and every source
    /// xref its inline facts cite, so a caller need not chase placeholders
    /// through nested citations by hand.
    /// </summary>
    public PersonRef ResolvePersonRef(PersonRef p) => p with
    {
        Xref = Resolve(p.Xref),
        Facts = [.. p.Facts.Select(f => f with { Citations = ResolveCitations(f.Citations) })],
    };

    public IReadOnlyList<Citation> ResolveCitations(IReadOnlyList<Citation> citations) =>
        [.. citations.Select(ResolveCitation)];

    private Citation ResolveCitation(Citation c)
    {
        var resolved = ResolveSource(c);
        return c.Url is { Length: > 0 } url ? resolved with { LinkXref = CitationLinks.Ensure(this, url, c.UrlTitle) } : resolved;
    }

    private Citation ResolveSource(Citation c)
    {
        string source = Resolve(c.Source);
        return ItemSourceRedirects.TryGetValue(source, out var replacement)
            ? c with { Source = replacement, SwappedFrom = source }
            : c with { Source = source };
    }
}
