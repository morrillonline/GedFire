using System.Text.Json.Nodes;
using GedCore.Apply;
using GedCore.Contract;
using GedCore.Drafting.ItemDrafting;
using GedCore.Policy;

namespace GedCore.Drafting;

public sealed record DraftResult(JsonObject? Changeset, IReadOnlyList<DraftDecision> Decisions, IReadOnlyList<string> Errors)
{
    public bool Success => Errors.Count == 0;
}

/// <summary>
/// Compiles findings into a changeset in the op dialect. The mechanical work is done the same way
/// every time (source reuse, one citation per source, page and grade, verbatim locators, QUAY ceilings);
/// the values, identity and note wording are the author's and arrive as input, so nothing is guessed.
/// </summary>
public sealed class ChangesetDrafter(IDraftLookup lookup, ChangesetPolicy? policy = null)
{
    const string BiographyCard = "Biography";
    const string MediaCard = "Media";

    /// <summary>The refusals the findings and notes earn before compiling against the document, without compiling them.</summary>
    /// <param name="complete">False for findings still open: a new person nothing links yet, or a finding with nothing to compile, is then not refused.</param>
    /// <param name="cited">Findings the drafted ones may cite but that are not drafted themselves.</param>
    /// <param name="notes">The biography's note entries; null when the findings are checked without their biography.</param>
    public IReadOnlyList<string> Check(
        IReadOnlyList<DraftFinding> findings, bool complete = true, IReadOnlyList<DraftFinding>? cited = null, IReadOnlyList<DraftNote>? notes = null) =>
        [.. DraftChecks.Check(findings, notes, lookup, new CitableFindings(findings, cited ?? []), complete)];

    /// <summary>
    /// The refusals the findings alone decide, with no document: QUAY ceilings, placeholder declarations, verbatim
    /// excerpts, one grade per quoted text, and the rest. Each is worded exactly as <see cref="Draft"/> words it.
    /// </summary>
    /// <param name="complete">False for findings still open: a new person nothing links yet, or a finding with nothing to compile, is then not refused.</param>
    /// <param name="cited">Findings the drafted ones may cite but that are not drafted themselves.</param>
    /// <param name="notes">The biography's note entries; null when the findings are checked without their biography.</param>
    public static IReadOnlyList<string> CheckWithoutDocument(
        IReadOnlyList<DraftFinding> findings, bool complete = true, IReadOnlyList<DraftFinding>? cited = null, IReadOnlyList<DraftNote>? notes = null) =>
        [.. DraftChecks.Check(findings, notes, null, new CitableFindings(findings, cited ?? []), complete)];

    /// <summary>The spouse relations between existing partners that compile onto the family they already share.</summary>
    public IReadOnlyList<FamilySubstitution> FamilySubstitutions(IReadOnlyList<DraftFinding> findings) => SpouseFamilies.Find(findings, lookup);

    /// <summary>
    /// Compiles <paramref name="findings"/> into a changeset, one item per target and card, and <paramref name="notes"/> into the
    /// item of the person they are on: the Biography card's item, else any item of that person, else an item of their own. A dead end
    /// among the findings drafts nothing and is reported as a dead-end decision.
    /// </summary>
    /// <param name="cited">
    /// Findings a note or fact may cite, whatever their target, that are not drafted: each lends a citation of its record, and
    /// nothing else comes from it. A finding in both lists is drafted; a finding that asserts nothing is only cited.
    /// </param>
    /// <param name="notes">
    /// The biography's note entries, in the order they are written. Every finding with a biography purpose must be cited by one;
    /// null drafts the findings without their biography, and leaves that unchecked.
    /// </param>
    /// <param name="media">Media objects to create or update and link, each drafted into an item of its own after the others.</param>
    public DraftResult Draft(
        IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftFinding>? cited = null, IReadOnlyList<DraftNote>? notes = null,
        IReadOnlyList<DraftMedia>? media = null)
    {
        var decisions = new List<DraftDecision>();
        var citable = new CitableFindings(findings, cited ?? []);
        var errors = DraftChecks.Check(findings, notes, lookup, citable).ToList();
        if (errors.Count == 0 && findings.Count > 0 && findings.All(f => f.IsDeadEnd) && notes is not { Count: > 0 } && media is not { Count: > 0 })
            errors.Add("every finding is a dead end, a search that found nothing, so there is nothing to draft.");
        if (errors.Count > 0) return new DraftResult(null, decisions, errors);
        notes ??= [];
        var grades = GradedTexts.Of(findings, notes, citable).Where(g => g.Drafted).ToLookup(g => g.Finding);

        var substitutions = FamilySubstitutions(findings);
        findings = SpouseFamilies.Apply(findings, substitutions);
        decisions.AddRange(SpouseFamilies.Decisions(findings, substitutions));

        var citedIds = DraftChecks.CitedIds(findings, notes);
        var drafted = findings.Where(f => f.HasClaims).ToList();
        citable = new CitableFindings(drafted, [.. findings.Where(f => !f.HasClaims).Concat(citable.CitedOnly).Where(f => citedIds.Contains(f.Id))]);
        var sources = SourcePlan.Build(drafted, citable.CitedOnly, notes.SelectMany(n => n.Cites).Select(c => c.Finding!), lookup, decisions);
        var newPeople = drafted.SelectMany(f => f.People).DistinctBy(p => p.Xref).ToDictionary(p => p.Xref);
        decisions.AddRange(MintedPeople(drafted));
        var itemDrafter = new ItemDrafter(sources, lookup, citable, newPeople) { FirstPerson = FirstPerson.Of(drafted, lookup) };

        var items = new List<(DraftTarget Target, JsonObject Item)>();
        var evidence = new JsonArray();
        foreach (var group in drafted.GroupBy(f => (f.Target.Xref, f.Target.Card)))
        {
            int number = items.Count + 1;
            items.Add((group.First().Target, itemDrafter.Draft(number, [.. group], decisions, errors)));
            foreach (var finding in group) evidence.Add(FindingEvidence.Describe(finding, number, sources.CitedRefOf(finding), grades[finding.Id]));
        }
        foreach (var finding in citable.CitedOnly) evidence.Add(FindingEvidence.DescribeCited(finding, sources.RefFor(finding), grades[finding.Id]));

        var noteDrafter = new NoteOpDrafter(new CitationBuilder(sources, citable), lookup);
        foreach (var noteOp in noteDrafter.Draft(notes, decisions, errors))
            ((JsonArray)ItemFor(noteOp.Record, items)["ops"]!).Add(noteOp.Op);

        foreach (var mediaOp in new MediaOpDrafter(lookup).Draft(media ?? [], decisions, errors))
            items.Add((new DraftTarget("", MediaCard, null),
                new JsonObject { ["item"] = items.Count + 1, ["target"] = mediaOp.Label, ["ops"] = new JsonArray(mediaOp.Op) }));

        var changeset = new JsonObject();
        if (sources.NewSources.Count > 0) changeset["newSources"] = sources.NewSources;
        changeset["items"] = new JsonArray([.. items.Select(i => (JsonNode)i.Item)]);
        changeset["findings"] = evidence;

        errors.AddRange(RelativeDuplicates(changeset));
        if (policy is not null) errors.AddRange(policy.Check(changeset.ToJsonString(), document: lookup));
        decisions.AddRange(findings.Where(f => f.IsDeadEnd).Select(DraftDecision.DeadEnd));
        return new DraftResult(changeset, decisions, errors);
    }

    // A person's notes join the item of their Biography card, else any item of theirs, else an item of their own.
    JsonObject ItemFor(string record, List<(DraftTarget Target, JsonObject Item)> items)
    {
        var mine = items.Where(i => i.Target.Xref == record).ToList();
        if (mine.FirstOrDefault(i => string.Equals(i.Target.Card, BiographyCard, StringComparison.OrdinalIgnoreCase)).Item is { } biography)
            return biography;
        if (mine.Count > 0) return mine[0].Item;

        var item = new JsonObject { ["item"] = items.Count + 1, ["target"] = BiographyLabel(record), ["ops"] = new JsonArray() };
        items.Add((new DraftTarget(record, BiographyCard, null), item));
        return item;
    }

    // The changeset refuses a garbled string anywhere in an item, so a garbled name is left out of the label.
    string BiographyLabel(string record) =>
        lookup.PersonName(record) is { Length: > 0 } name && GarbledText.Find(name) is null
            ? $"{record} {GedNamePayload.Plain(name)} {BiographyCard}"
            : $"{record} {BiographyCard}";

    // The same refusal validation gives, so a draft that would be refused is never written.
    IReadOnlyList<string> RelativeDuplicates(JsonObject changeset) =>
        Changeset.Read(changeset.ToJsonString()).Changeset is { } parsed
            ? RelativeDuplicateCheck.Check(parsed.Items.SelectMany(i => i.Ops), lookup)
            : [];

    static IEnumerable<DraftDecision> MintedPeople(IReadOnlyList<DraftFinding> findings) =>
        findings.SelectMany(f => f.People.Select(p => (Finding: f, Person: p)))
            .GroupBy(x => x.Person.Xref)
            .Select(g => new DraftDecision(DraftDecisionKinds.MintedPerson,
                $"{g.Key} for {g.First().Person.Name}, created through a relation",
                [.. g.Select(x => x.Finding.Id).Distinct()]));
}
