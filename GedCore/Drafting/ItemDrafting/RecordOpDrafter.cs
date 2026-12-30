using System.Text.Json.Nodes;
using static GedCore.Drafting.ItemDrafting.DraftOps;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>Drafts the deletion and merging of whole records, which come after every other op of the item.</summary>
internal sealed class RecordOpDrafter(IIdentityEvidence tree)
{
    public static bool Drafts(DraftRelation relation) =>
        relation.Kind is DraftRelation.DeleteFamily or DraftRelation.DeletePerson or DraftRelation.Merge;

    public IEnumerable<JsonObject> RecordOps(IReadOnlyList<DraftFinding> group, List<DraftDecision> decisions)
    {
        var stated = group.SelectMany(f => f.Relations.Where(Drafts).Select(r => (Finding: f.Id, Relation: r)));
        foreach (var same in stated.Select(s => (s.Finding, Op: RecordOp(s.Relation))).GroupBy(s => s.Op.ToJsonString()))
        {
            List<string> findings = [.. same.Select(s => s.Finding).Distinct()];
            var op = same.First().Op;
            decisions.Add(new DraftDecision(DraftDecisionKinds.Open,
                $"{Describe(op)} cites nothing in the tree; confirm the finding's evidence in review", findings));
            yield return Backed(op, findings);
        }
    }

    JsonObject RecordOp(DraftRelation relation) => relation.Kind switch
    {
        DraftRelation.DeleteFamily => new JsonObject { ["op"] = "deleteFamily", ["family"] = relation.Family },
        DraftRelation.DeletePerson => new JsonObject { ["op"] = "deletePerson", ["person"] = relation.Person },
        _ => MergeOp(relation),
    };

    JsonObject MergeOp(DraftRelation relation)
    {
        var op = new JsonObject
        {
            ["op"] = tree.IsFamily(relation.Person) == true ? "mergeFamily" : "mergePerson",
            ["survivor"] = relation.Person,
            ["duplicate"] = relation.Other,
        };
        if (relation.Resolutions.Count > 0) op["facts"] = new JsonArray([.. relation.Resolutions.Select(Resolution)]);
        return op;
    }

    static JsonNode Resolution(DraftMergeFact resolution)
    {
        var node = new JsonObject { ["fact"] = resolution.Fact };
        foreach (var (name, value) in new[] { ("keep", resolution.Keep), ("value", resolution.Value), ("date", resolution.Date), ("place", resolution.Place) })
            if (value is not null) node[name] = value;
        return node;
    }

    static string Describe(JsonObject op) => (string)op["op"]! switch
    {
        "deleteFamily" => $"deleting family {op["family"]}",
        "deletePerson" => $"deleting {op["person"]}",
        _ => $"merging {op["duplicate"]} into {op["survivor"]}",
    };
}
