using System.Text.Json.Nodes;
using GedCore.Apply;
using GedCore.Drafting.ItemDrafting;

namespace GedCore.Drafting;

/// <summary>
/// Compiles the findings aimed at one target into a changeset item: one citation per
/// (source, page, grade), quoting nothing of the record, the relationship ops that
/// create new people and families, and one vital op per distinct fact value. A cite of another
/// finding adds that finding's citation and drafts nothing from it.
/// </summary>
internal sealed class ItemDrafter
{
    readonly AssertionExpander _assertions;
    readonly RelationOpDrafter _relations;
    readonly VitalOpDrafter _vitals;
    readonly WithdrawalOpDrafter _withdrawals;
    readonly CitationOpDrafter _citationOps = new();
    readonly CorrectionOpDrafter _corrections;
    readonly RecordOpDrafter _records;

    public ItemDrafter(
        SourcePlan sources, IDraftLookup history, CitableFindings citable, IReadOnlyDictionary<string, DraftPerson> newPeople)
    {
        _assertions = new AssertionExpander(sources, history, citable);
        _relations = new RelationOpDrafter(newPeople, history);
        _vitals = new VitalOpDrafter(history);
        _withdrawals = new WithdrawalOpDrafter(history);
        _corrections = new CorrectionOpDrafter(history);
        _records = new RecordOpDrafter(history);
    }

    /// <summary>The first person of an empty tree, created on their own by the item of the finding that declares them.</summary>
    public string? FirstPerson { get; init; }

    public JsonObject Draft(int number, IReadOnlyList<DraftFinding> group, List<DraftDecision> decisions, List<string> errors)
    {
        _relations.BeginItem();
        var ops = new JsonArray();
        var declaringFirst = group.Where(f => f.People.Any(p => p.Xref == FirstPerson)).Select(f => f.Id).ToList();
        if (declaringFirst.Count > 0) ops.Add(_relations.FirstPersonOp(FirstPerson!, declaringFirst));
        var withdrawals = group.SelectMany(f => f.Facts.Where(x => x.Withdraw is not null).Select(x => (Finding: f, Fact: x))).ToList();
        var asserted = group.SelectMany(f => f.Facts.Where(x => x.CitesFinding).SelectMany(x => _assertions.Assert(f, x))).ToList();
        errors.AddRange(_assertions.PagelessCitationErrors(asserted));
        var relations = group.SelectMany(f => f.Relations.Where(r => r.CitesFinding).SelectMany(r => _assertions.AssertRelation(f, r))).ToList();
        var claims = asserted.Select(a => new Claim(a.Finding, a.Cite))
            .Concat(relations.Select(r => new Claim(r.Finding, r.Cite!)))
            .ToList();
        var citations = CitationBuilder.Build(claims);

        var vitals = _vitals.VitalOps([.. asserted.Where(a => !a.Fact.CiteOnly)], citations, decisions).ToList();
        var sexCorrections = vitals.Where(op => (string?)op["fact"] == "SEX"
            && !Placeholder.IsPlaceholder((string)op["record"]!)).ToHashSet();
        foreach (var correction in vitals.Where(sexCorrections.Contains)) ops.Add(correction);
        foreach (var link in _relations.LinkOps(relations, group, citations, decisions)) ops.Add(link);
        foreach (var removal in _relations.RemovalOps(group, decisions)) ops.Add(removal);
        foreach (var withdrawal in _withdrawals.FactWithdrawals(withdrawals, decisions)) ops.Add(withdrawal);
        foreach (var vital in vitals.Where(op => !sexCorrections.Contains(op))) ops.Add(vital);
        foreach (var citation in _citationOps.FactCitationOps([.. asserted.Where(a => a.Fact.CiteOnly)], citations)) ops.Add(citation);
        foreach (var commentary in CitationOpDrafter.CommentaryOps(group)) ops.Add(commentary);
        foreach (var correction in _corrections.CorrectionOps(group, decisions)) ops.Add(correction);
        foreach (var record in _records.RecordOps(group, decisions)) ops.Add(record);

        var item = new JsonObject { ["item"] = number, ["target"] = Label(group[0].Target) };
        if (_relations.PeopleDeclarations() is { } people) item["people"] = people;
        item["ops"] = ops;
        return item;
    }

    static string Label(DraftTarget target) =>
        string.Join(' ', new[] { target.Xref, target.Name, target.Card }.Where(p => p is not null));
}
