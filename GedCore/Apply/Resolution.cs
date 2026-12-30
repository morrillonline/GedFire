namespace GedCore.Apply;

/// <summary>
/// Lookup context shared by validation and application. During validation
/// nothing is created, so ops that will create records register the xref in
/// <see cref="Planned"/> as they are validated (in application order); later
/// ops can then validate references to not-yet-existing records. During
/// application the created records are in the live document, so
/// <see cref="Planned"/> stays empty and lookups hit <see cref="Existing"/>.
/// </summary>
internal sealed class ResolutionContext(GedDocument doc)
{
    /// <summary>Xrefs that earlier ops in this run will create.</summary>
    public HashSet<string> Planned { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, string> PlannedSex { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The changeset-wide placeholder registry, shared by every op's
    /// validation within one selected changeset.
    /// </summary>
    public PlaceholderRegistry Placeholders { get; } = new();

    /// <summary>
    /// New families this changeset has already validated as creating, each
    /// with its partner pair and exact marriage-date identity -- consulted
    /// by the same-partner-same-date conflict check alongside existing
    /// shared families, so a second createOrUpdateSpouse op earlier in the
    /// same changeset can be caught, not just a collision with the document
    /// as it already stood.
    /// </summary>
    public List<PlannedMarriage> PlannedMarriages { get; } = [];

    /// <summary>The notes earlier ops will write, as (record, exact text), so a later op may be placed after one.</summary>
    public HashSet<(string Record, string Text)> PlannedNotes { get; } = [];

    public bool Known(string xref) => doc.ByXref.ContainsKey(xref) || Planned.Contains(xref);

    public GedRecord? Existing(string xref) =>
        doc.ByXref.TryGetValue(xref, out var rec) ? rec : null;

    /// <summary>Whether the xref is an INDI in the document or a placeholder an earlier op created as a person.</summary>
    public bool IsPerson(string xref) =>
        Existing(xref) is { } existing
            ? existing.Tag == "INDI"
            : Placeholders.TryGetKind(xref, out var kind) && kind == PlaceholderKind.Person;

    /// <summary>Whether the xref is, or an earlier op makes it, a person or family: the records that hold facts and own citations.</summary>
    public bool HoldsFacts(string xref) =>
        Existing(xref) is { } existing
            ? existing.Tag is "INDI" or "FAM"
            : !Placeholder.IsPlaceholder(xref)
              || Placeholders.TryGetKind(xref, out var kind) && kind is PlaceholderKind.Person or PlaceholderKind.Family;

    public IEnumerable<GedRecord> RecordsOfType(string tag) =>
        doc.Records.Where(r => r.Tag == tag);
}

/// <summary>
/// Outcome of resolving a fact selector on a record. <see cref="Fact"/> is
/// non-null iff exactly one instance matched. <see cref="TagCount"/> counts
/// all same-tag instances; <see cref="MatchCount"/> counts those passing the
/// match selector (all of them when no selector was given).
/// </summary>
internal sealed record FactResolution(GedRecord? Fact, int TagCount, int MatchCount)
{
    public bool Ambiguous => MatchCount > 1;
}

/// <summary>
/// One new family this changeset has already validated as creating for
/// <see cref="PartnerA"/> and <see cref="PartnerB"/>, with the exact
/// marriage-date identity it supplied. <see cref="FamilyRef"/> is the
/// placeholder that names the new family (for the conflict message).
/// </summary>
internal sealed record PlannedMarriage(string PartnerA, string PartnerB, GedDate.ExactDateIdentity Date, string FamilyRef);

/// <summary>Outcome of resolving a PersonRef.</summary>
internal enum PersonHit { Link, Create }
internal sealed record PersonResolution(PersonHit Hit, GedRecord? Record, string? Error)
{
    public static PersonResolution Fail(string error) => new(PersonHit.Link, null, error);
}

/// <summary>
/// Outcome of resolving which FAM a relationship op targets: an existing
/// record, a new record to create under <see cref="CreateXref"/>, a record
/// an earlier op in this run creates (<see cref="Planned"/> — inspectable
/// only at apply time), or an error.
/// </summary>
internal sealed record FamilyResolution(GedRecord? Family, string? CreateXref, bool Planned, string? Error)
{
    public static FamilyResolution Fail(string error) => new(null, null, false, error);

    /// <summary>
    /// The resolved family for the non-create branch of an Apply method.
    /// Validate should already have rejected any <see cref="Error"/> case,
    /// so a null <see cref="Family"/> reaching here means Apply's re-resolution
    /// disagreed with Validate's — surface that loudly and specifically instead
    /// of null-dereferencing three frames deeper in <c>Kin.SetPartner</c>.
    /// </summary>
    public GedRecord RequireFamily(string context) =>
        Family ?? throw new InvalidOperationException(
            $"{context}: family did not resolve at apply time" +
            (Error is not null ? $" ({Error})" : " (no error recorded)"));
}

/// <summary>
/// Read-only resolvers shared by op validation and op application, so both
/// phases derive create-vs-update-vs-no-op decisions from the same logic.
/// </summary>
internal static class Resolve
{
    /// <summary>
    /// Find the fact instance(s) with <paramref name="tag"/> on
    /// <paramref name="record"/> that pass <paramref name="match"/>.
    /// Date comparison is zero-padding-insensitive (the file zero-pads days).
    /// </summary>
    public static FactResolution Fact(GedRecord record, string tag, FactMatch? match)
    {
        var instances = record.ChildrenByTag(tag).ToList();
        var matched = instances.Where(f => Matches(f, match)).ToList();
        return new FactResolution(
            matched.Count == 1 ? matched[0] : null, instances.Count, matched.Count);
    }

    /// <summary>Every fact instance with <paramref name="tag"/> on <paramref name="record"/> that passes <paramref name="match"/>.</summary>
    public static List<GedRecord> Facts(GedRecord record, string tag, FactMatch? match) =>
        [.. record.ChildrenByTag(tag).Where(f => Matches(f, match))];

    private static bool Matches(GedRecord fact, FactMatch? match)
    {
        if (match is null) return true;
        if (match.Text is not null && fact.Value != match.Text) return false;
        // A blank date or place selects the instance that has none.
        if (match.Date is not null &&
            !(match.Date.Length == 0 ? !fact.ChildrenByTag("DATE").Any(d => d.Value.Length > 0)
                : fact.ChildrenByTag("DATE").Any(d => NodeBuilder.PadDay(d.Value) == NodeBuilder.PadDay(match.Date))))
            return false;
        if (match.Place is not null &&
            !(match.Place.Length == 0 ? !fact.ChildrenByTag("PLAC").Any(p => p.Value.Length > 0)
                : fact.ChildrenByTag("PLAC").Any(p => p.Value == match.Place)))
            return false;
        return true;
    }

    /// <summary>
    /// Resolve a PersonRef: link to an existing INDI, create the inline
    /// person, or fail. An inline ref whose xref already exists with the
    /// identical NAME degrades to a link — this is what makes whole-changeset
    /// re-runs no-ops; a different NAME is refused.
    ///
    /// Creating a new person requires an @New&lt;token&gt;@ placeholder — a
    /// real, currently-unused xref is rejected, not silently accepted. The
    /// placeholder is registered
    /// in <see cref="ResolutionContext.Placeholders"/> as it is first seen; a
    /// later creation-capable occurrence of the same token must agree on
    /// kind and (when both supply one) name/sex.
    /// </summary>
    public static PersonResolution Person(ResolutionContext ctx, PersonRef p)
    {
        if (p.Xref == GedRecord.VoidPointer)
            return PersonResolution.Fail($"{GedRecord.VoidPointer} is not an addressable record");
        if (Placeholder.RejectRealRecordCollision(ctx, p.Xref) is string collision)
            return PersonResolution.Fail(collision);
        var existing = ctx.Existing(p.Xref);
        if (existing is null)
        {
            if (ctx.Planned.Contains(p.Xref))
            {
                if (Placeholder.IsPlaceholder(p.Xref))
                {
                    if (!ctx.Placeholders.TryGetKind(p.Xref, out var kind) || kind != PlaceholderKind.Person)
                        return PersonResolution.Fail($"{p.Xref} is registered as a different kind of placeholder");
                    if (p.IsInline)
                    {
                        var conflict = ctx.Placeholders.Register(p.Xref, PlaceholderKind.Person, p.Name, p.Sex);
                        if (conflict is not null) return PersonResolution.Fail(conflict);
                    }
                }
                return new PersonResolution(PersonHit.Link, null, null);
            }
            if (!p.IsInline)
                return PersonResolution.Fail($"person {p.Xref} not in file (give name/sex to create inline)");
            if (!Placeholder.IsPlaceholder(p.Xref))
                return PersonResolution.Fail(
                    $"{p.Xref} is not a placeholder — creating a new person requires an @New<token>@ xref " +
                    "(apply mints the real identity), not a caller-chosen one");
            var registerError = ctx.Placeholders.Register(p.Xref, PlaceholderKind.Person, p.Name, p.Sex);
            if (registerError is not null) return PersonResolution.Fail(registerError);
            return new PersonResolution(PersonHit.Create, null, null);
        }
        if (existing.Tag != "INDI")
            return PersonResolution.Fail($"{p.Xref} is not an INDI record");
        if (p.IsInline && existing.FirstChild("NAME")?.Value != p.Name)
            return PersonResolution.Fail(
                $"{p.Xref} exists with a different name " +
                $"('{existing.FirstChild("NAME")?.Value}' vs '{p.Name}'); refusing inline create");
        return new PersonResolution(PersonHit.Link, existing, null);
    }

    /// <summary>
    /// Resolve the FAM a spouse op targets. A named existing FAM is used
    /// as-is; a named unused xref means create; with no family named, the two
    /// people must share exactly one existing FAM (creating a family always
    /// requires an explicit new xref so changesets stay reviewable).
    /// </summary>
    public static FamilyResolution SpouseFamily(
        ResolutionContext ctx, string person, PersonRef spouse, string? familyXref)
    {
        if (familyXref is not null) return NamedFamily(ctx, familyXref);

        var spouseExists = ctx.Existing(spouse.Xref) is not null;
        if (!spouseExists)
            return FamilyResolution.Fail(
                $"{spouse.Xref} is new; supply a new family xref to create the marriage");

        var shared = ctx.RecordsOfType("FAM")
            .Where(f => IsPartner(f, person) && IsPartner(f, spouse.Xref))
            .ToList();
        return shared.Count switch
        {
            1 => new FamilyResolution(shared[0], null, false, null),
            0 => FamilyResolution.Fail(
                $"{person} and {spouse.Xref} share no family; supply a family xref to create one"),
            _ => FamilyResolution.Fail(
                $"{person} and {spouse.Xref} share {shared.Count} families; supply the family xref"),
        };
    }

    /// <summary>Resolve the FAM a child op targets (family xref is mandatory).</summary>
    public static FamilyResolution ChildFamily(ResolutionContext ctx, string familyXref) =>
        NamedFamily(ctx, familyXref);

    /// <summary>
    /// Resolve the FAM a parent op targets: the person's single FAMC family,
    /// or the named one of several, or a new FAM (named unused xref) when the
    /// person has none.
    /// </summary>
    public static FamilyResolution ParentFamily(
        ResolutionContext ctx, GedRecord person, string? familyXref)
    {
        var famcs = person.ChildrenByTag("FAMC").Select(f => f.Value).ToList();
        if (familyXref is not null)
        {
            var named = NamedFamily(ctx, familyXref);
            bool ownsViaFamc = famcs.Contains(familyXref);
            bool ownsViaChil = named.Family?.Children.Any(
                c => c.Tag == "CHIL" && c.Value == person.Xref) ?? false;
            if (named.Family is not null && !ownsViaFamc && !ownsViaChil)
                return FamilyResolution.Fail(
                    $"{familyXref} exists but is not a FAMC of {person.Xref} " +
                    "(use createOrUpdateChild to place the person in it first)");
            return named;
        }
        return famcs.Count switch
        {
            1 => ctx.Existing(famcs[0]) is { Tag: "FAM" } fam
                ? new FamilyResolution(fam, null, false, null)
                : FamilyResolution.Fail($"FAMC {famcs[0]} of {person.Xref} does not resolve to a FAM"),
            0 => FamilyResolution.Fail(
                $"{person.Xref} has no parent family; supply a new family xref to create one"),
            _ => FamilyResolution.Fail(
                $"{person.Xref} has {famcs.Count} parent families; supply the family xref"),
        };
    }

    /// <summary>
    /// Resolve a named family xref against the document/plan. Creating a new
    /// family requires an @New&lt;token&gt;@ placeholder — a real,
    /// currently-unused xref is rejected, not silently accepted.
    /// </summary>
    private static FamilyResolution NamedFamily(ResolutionContext ctx, string familyXref)
    {
        if (familyXref == GedRecord.VoidPointer)
            return FamilyResolution.Fail($"{GedRecord.VoidPointer} is not an addressable record");
        if (Placeholder.RejectRealRecordCollision(ctx, familyXref) is string collision)
            return FamilyResolution.Fail(collision);
        var existing = ctx.Existing(familyXref);
        if (existing is not null)
            return existing.Tag == "FAM"
                ? new FamilyResolution(existing, null, false, null)
                : FamilyResolution.Fail($"{familyXref} is not a FAM record");
        if (ctx.Planned.Contains(familyXref))
        {
            if (Placeholder.IsPlaceholder(familyXref) &&
                (!ctx.Placeholders.TryGetKind(familyXref, out var kind) || kind != PlaceholderKind.Family))
                return FamilyResolution.Fail($"{familyXref} is registered as a different kind of placeholder");
            return new FamilyResolution(null, null, true, null);
        }
        if (!Placeholder.IsPlaceholder(familyXref))
            return FamilyResolution.Fail(
                $"{familyXref} is not a placeholder — creating a new family requires an @New<token>@ xref " +
                "(apply mints the real identity), not a caller-chosen one");
        var registerError = ctx.Placeholders.Register(familyXref, PlaceholderKind.Family);
        if (registerError is not null) return FamilyResolution.Fail(registerError);
        return new FamilyResolution(null, familyXref, false, null);
    }

    public static bool IsPartner(GedRecord fam, string xref) =>
        fam.Children.Any(c => c.Tag is "HUSB" or "WIFE" && c.Value == xref);

    /// <summary>Every existing citation of <paramref name="source"/> on a structure, in file order.</summary>
    public static List<GedRecord> CitationsOnStructure(GedRecord structure, string source) =>
        [.. structure.ChildrenByTag("SOUR").Where(s => s.Value == source)];

    /// <summary>As above, also counting citations of the sources being swapped out for <paramref name="source"/>.</summary>
    public static List<GedRecord> CitationsOnStructure(GedRecord structure, string source, IReadOnlySet<string> alsoSources) =>
        [.. structure.ChildrenByTag("SOUR").Where(s => s.Value == source || alsoSources.Contains(s.Value))];

    /// <summary>
    /// The same-partner-same-date marriage conflict check: a person may have
    /// multiple spouse-family records with the same partner, but not two
    /// marriages to that same
    /// partner on the same exact date. Symmetric in the two partners and
    /// blind to family xref choice; searches both families the two people
    /// already share and family creations validated earlier in this same
    /// changeset. Returns the xrefs/placeholders of every conflicting family
    /// found, empty when there is no conflict.
    /// </summary>
    public static List<string> SameDateMarriageConflicts(
        ResolutionContext ctx, string partnerA, string partnerB, GedDate.ExactDateIdentity date)
    {
        var conflicts = new List<string>();

        foreach (var fam in Kin.SharedFamilies(ctx, partnerA, partnerB))
        {
            var marrDate = fam.FirstChild("MARR")?.FirstChild("DATE")?.FullValue();
            if (GedDate.ExactFullDateIdentity(marrDate) is { } existingDate && existingDate == date)
                conflicts.Add(fam.Xref!);
        }

        foreach (var planned in ctx.PlannedMarriages)
        {
            bool samePair = (planned.PartnerA == partnerA && planned.PartnerB == partnerB)
                          || (planned.PartnerA == partnerB && planned.PartnerB == partnerA);
            if (samePair && planned.Date == date)
                conflicts.Add(planned.FamilyRef);
        }

        return conflicts;
    }
}
