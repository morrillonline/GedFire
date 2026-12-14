using System.Text.Json.Nodes;

namespace GedCore.Correlation;

/// <summary>
/// Adds facts and relations to a draft so that a re-run is safe: an item the draft already holds is not added twice, and a
/// relation for a link the draft holds adds its new cites to that link and replaces its commentary.
/// </summary>
public static class DraftAdditions
{
    static readonly string[] LinkFields = ["kind", "role", .. DraftXrefs.RelationFields];

    public static void AddFacts(JsonArray facts, IEnumerable<JsonObject> added)
    {
        foreach (var fact in added)
            if (!facts.Any(held => JsonNode.DeepEquals(held, fact))) facts.Add(fact.DeepClone());
    }

    public static void AddRelations(JsonArray relations, IEnumerable<JsonObject> added)
    {
        foreach (var relation in added)
        {
            if (relations.OfType<JsonObject>().FirstOrDefault(held => SameLink(held, relation)) is { } link) Merge(link, relation);
            else relations.Add(relation.DeepClone());
        }
    }

    // A comment citing no source is its own entry, apart from the link it comments on.
    static bool SameLink(JsonObject held, JsonObject added) =>
        IsCommentaryOnly(held) == IsCommentaryOnly(added)
        && LinkFields.All(field => DraftXrefs.Text(held[field]) == DraftXrefs.Text(added[field]));

    static bool IsCommentaryOnly(JsonObject relation) => relation["commentaryOnly"] is JsonValue flag && flag.TryGetValue(out bool on) && on;

    static void Merge(JsonObject link, JsonObject added)
    {
        if (added["commentary"] is { } commentary) link["commentary"] = commentary.DeepClone();
        if (added["cites"] is JsonArray cites)
        {
            var held = DraftXrefs.List(link, "cites");
            foreach (var cite in cites.Where(c => !held.Any(h => JsonNode.DeepEquals(h, c))))
                held.Add(cite!.DeepClone());
        }
        if (added["notDuplicateOf"] is JsonArray rivals) Union(DraftXrefs.List(link, "notDuplicateOf"), rivals.Select(DraftXrefs.Text).OfType<string>());
    }

    /// <summary>Adds each xref <paramref name="list"/> does not hold yet.</summary>
    public static void Union(JsonArray list, IEnumerable<string> xrefs)
    {
        foreach (string xref in xrefs.Where(x => !list.Any(held => DraftXrefs.Text(held) == x)).ToList())
            list.Add(xref);
    }
}
