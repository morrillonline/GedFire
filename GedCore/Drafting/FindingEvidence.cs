using System.Text.Json.Nodes;

namespace GedCore.Drafting;

/// <summary>
/// The changeset's table of findings: each entry holds what a reviewer needs to weigh the finding (its verbatim
/// extract, its source and the source's classes, the grade of each claim and of each text of the extract cited, the search
/// that found the record, and the identity argument correlation wrote), keyed by the id the ops name in their "findings", so a
/// changeset carries its own evidence.
/// </summary>
internal static class FindingEvidence
{
    public static JsonObject Describe(DraftFinding finding, int item, string? sourceRef, IEnumerable<GradedText> grades)
    {
        var evidence = new JsonObject
        {
            ["id"] = finding.Id,
            ["item"] = item,
            ["extract"] = finding.Extract,
            ["source"] = SourceOf(finding.Source, sourceRef),
            ["claims"] = new JsonArray([.. Claims(finding)]),
        };
        SetGrades(evidence, finding, grades);
        SetSearch(evidence, finding);
        SetCorrections(evidence, finding);
        if (finding.Argument is not null) evidence["argument"] = finding.Argument.DeepClone();
        return evidence;
    }

    /// <summary>
    /// A finding that is only cited, never drafted: its record and extract, with no item and no claims of its own. Its identity
    /// argument concerns its own target, not the item that cites it, so it is left out.
    /// </summary>
    public static JsonObject DescribeCited(DraftFinding finding, string? sourceRef, IEnumerable<GradedText> grades)
    {
        var evidence = new JsonObject
        {
            ["id"] = finding.Id,
            ["extract"] = finding.Extract,
            ["source"] = SourceOf(finding.Source, sourceRef),
        };
        SetGrades(evidence, finding, grades);
        SetSearch(evidence, finding);
        return evidence;
    }

    // Why each held thing the finding changes is wrong, in the author's words.
    static void SetCorrections(JsonObject evidence, DraftFinding finding)
    {
        var reasons = finding.Corrections
            .Select(c => $"{c.Kind} of {c.Source}{(c.Record.Length > 0 ? $" on {c.Record}" : "")}: {c.Reason}")
            .Concat(finding.Facts.Where(f => f.ReplaceHeld is not null).Select(f => $"{f.Tag} of {f.Record} replaced: {f.ReplaceHeld}"))
            .Select(reason => (JsonNode)reason)
            .ToArray();
        if (reasons.Length > 0) evidence["corrections"] = new JsonArray(reasons);
    }

    // The search that found the record, exactly as the finding wrote it: the reviewer's account of how it was found.
    static void SetSearch(JsonObject evidence, DraftFinding finding)
    {
        if (finding.SearchJson is not null) evidence["search"] = finding.SearchJson.DeepClone();
    }

    /// <summary>What a finding records, with no item, grades or argument: its extract, its source and its claims, as the table words them.</summary>
    public static JsonNode Summary(DraftFinding finding) => new JsonObject
    {
        ["id"] = finding.Id,
        ["extract"] = finding.Extract,
        ["source"] = SourceOf(finding.Source, finding.Source.Ref),
        ["claims"] = new JsonArray([.. Claims(finding)]),
    };

    static IEnumerable<JsonNode> Claims(DraftFinding finding) =>
        finding.Facts.Where(f => !f.CommentaryOnly).Select(FactClaim).Concat(finding.Relations.Where(r => r.CitesFinding).Select(RelationClaim));

    // Each text of the extract the changeset cites, once, with its one grade; an excerpt is named, the whole extract is not.
    static void SetGrades(JsonObject evidence, DraftFinding finding, IEnumerable<GradedText> grades)
    {
        var entries = grades.DistinctBy(g => (g.Text, g.Quay)).Select(g =>
        {
            var entry = new JsonObject { ["quay"] = g.Quay };
            if (g.Text != finding.Extract) entry["excerpt"] = g.Text;
            return (JsonNode)entry;
        }).ToList();
        if (entries.Count > 0) evidence["grades"] = new JsonArray([.. entries]);
    }

    static JsonObject SourceOf(DraftSource source, string? sourceRef)
    {
        var node = new JsonObject();
        Set(node, "ref", sourceRef);
        node["name"] = source.Name;
        Set(node, "author", source.Author);
        Set(node, "publication", source.Publication);
        Set(node, "url", source.Url);
        Set(node, "itemUrl", source.ItemUrl);
        Set(node, "itemTitle", source.ItemTitle);
        Set(node, "locator", source.Locator);
        Set(node, "accessed", source.Accessed);
        node["class"] = source.Class;
        node["information"] = source.Information;
        return node;
    }

    static JsonNode FactClaim(DraftFact fact)
    {
        var node = new JsonObject { ["record"] = fact.Record, ["fact"] = fact.Tag };
        Set(node, "date", fact.Date);
        Set(node, "place", fact.Place);
        Set(node, "value", fact.Value);
        if (fact.AllowSurnameChange) node["allowSurnameChange"] = true;
        node["quay"] = fact.Quay;
        Set(node, "excerpt", fact.Excerpt);
        Set(node, "class", fact.Class);
        Set(node, "information", fact.Information);
        Set(node, "replaceHeld", fact.ReplaceHeld);
        Set(node, "withdraw", fact.Withdraw);
        return node;
    }

    static JsonNode RelationClaim(DraftRelation relation)
    {
        var node = new JsonObject { ["relation"] = relation.Kind, ["person"] = relation.Person, ["other"] = relation.Other };
        Set(node, "family", relation.Family);
        Set(node, "role", relation.Role);
        node["quay"] = relation.Quay;
        Set(node, "excerpt", relation.Excerpt);
        return node;
    }

    static void Set(JsonObject node, string name, string? value)
    {
        if (value is not null) node[name] = value;
    }
}
