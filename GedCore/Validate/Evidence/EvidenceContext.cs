using GedCore.Apply;

namespace GedCore.Validate.Evidence;

/// <summary>A note an op wrote, with its record resolved.</summary>
internal sealed record NoteWrite(int Item, CreateOrUpdateNoteOp Op, string Record);

/// <summary>A person an item creates: the placeholder the changeset names, the xref apply minted, and the name.</summary>
internal sealed record CreatedPerson(int Item, string Placeholder, string Xref, string Name);

/// <summary>
/// What the evidence rules read: the document before and after the selected items, what each item wrote, the
/// changeset's findings table, and the findings the caller supplied.
/// </summary>
internal sealed class EvidenceContext
{
    readonly IReadOnlyDictionary<string, string> _minted;
    readonly IReadOnlyDictionary<string, EvidenceFinding>? _supplied;

    public EvidenceContext(EvidenceRequest request, ApplyJournal journal, GedDocument before, GedDocument after)
    {
        Before = before;
        After = after;
        Journal = journal;
        _minted = journal.Minted;
        _supplied = request.Findings?.GroupBy(f => f.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        Options = request.Options;
        Table = FindingsTable.Read(request.ChangesetJson);
        Items = [.. request.Changeset.Items.Where(i => request.Items.Contains(i.Number))];
        Notes = [.. Items.SelectMany(i => i.Ops.OfType<CreateOrUpdateNoteOp>().Select(op => new NoteWrite(i.Number, op, Resolve(op.Record))))];
        NewSources = [.. request.Changeset.NewSources.SelectMany(g => g.Ops).Concat(Items.SelectMany(i => i.Ops))
            .OfType<CreateOrUpdateSourceOp>().Where(op => Placeholder.IsPlaceholder(op.Xref)).DistinctBy(op => op.Xref)];
        NewPeople = [.. Items.SelectMany(i => i.Ops.SelectMany(EvidenceOps.PeopleOf).Where(p => p.IsInline)
            .DistinctBy(p => p.Xref).Select(p => new CreatedPerson(i.Number, p.Xref, Resolve(p.Xref), p.Name!)))];
    }

    public GedDocument Before { get; }
    public GedDocument After { get; }
    public ApplyJournal Journal { get; }
    public EvidenceOptions Options { get; }
    public FindingsTable Table { get; }
    public IReadOnlyList<ChangeItem> Items { get; }
    public IReadOnlyList<NoteWrite> Notes { get; }
    public IReadOnlyList<CreatedPerson> NewPeople { get; }

    /// <summary>The source ops that create a source, each keyed by its placeholder once.</summary>
    public IReadOnlyList<CreateOrUpdateSourceOp> NewSources { get; }

    public bool FindingsSupplied => _supplied is not null;

    /// <summary>The real xref apply minted for a placeholder; any other xref unchanged.</summary>
    public string Resolve(string xref) => _minted.TryGetValue(xref, out var real) ? real : xref;

    public bool WasCreated(string xref) => _minted.Values.Contains(xref);

    public GedRecord? Record(string xref) => After.ByXref.GetValueOrDefault(xref);

    /// <summary>The supplied findings a citation names; none for a citation that names none, or when none were supplied.</summary>
    public IEnumerable<EvidenceFinding> SourceFindings(Citation citation) =>
        citation.Findings.Select(SuppliedFinding).OfType<EvidenceFinding>();

    public EvidenceFinding? SuppliedFinding(string id) => _supplied?.GetValueOrDefault(id);

    public bool IsSupplied(string id) => _supplied?.ContainsKey(id) ?? false;

    /// <summary>The cited text of a write: each evidence citation's page and extract, and the extracts of the findings it names.</summary>
    public CitedText TextOf(IEnumerable<Citation> citations) =>
        new(citations.Where(IsEvidence).SelectMany(c => new[] { c.Page, c.DataText }.Concat(SourceFindings(c).Select(f => f.Extract))));

    /// <summary>The titles of the sources the evidence citations cite, as the document holds them after the items.</summary>
    public CitedText TitlesOf(IEnumerable<Citation> citations) =>
        new(citations.Where(IsEvidence).Select(c => Record(Resolve(c.Source))?.FirstChild("TITL")?.FullValue()));

    public static bool IsEvidence(Citation citation) => !citation.IsCommentaryOnly;

    /// <summary>Every citation the selected items' ops carry.</summary>
    public IEnumerable<Citation> ItemCitations => Items.SelectMany(ItemCitationsOf);

    /// <summary>Every citation one item's ops carry.</summary>
    public IEnumerable<Citation> ItemCitationsOf(ChangeItem item) => item.Ops.SelectMany(EvidenceOps.CitationsOf);

    /// <summary>The citations the selected items give one fact: those of the writes on it, and of citation ops that cite it.</summary>
    public IReadOnlyList<Citation> FactCitations(string record, string tag) =>
    [
        .. Journal.Facts.Where(f => f.Record == record && f.Tag == tag).SelectMany(f => f.Citations),
        .. Items.SelectMany(i => i.Ops).OfType<CreateOrUpdateCitationOp>()
            .Where(op => op.Fact == tag && Resolve(op.Record) == record).SelectMany(op => op.Citations),
    ];

    public static bool HasCommentary(IEnumerable<Citation> citations) => citations.Any(c => !string.IsNullOrWhiteSpace(c.Commentary));
}
