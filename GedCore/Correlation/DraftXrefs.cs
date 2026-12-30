using System.Text.Json.Nodes;
using GedCore.Drafting;

namespace GedCore.Correlation;

/// <summary>Where a finding's draft names records, and the edits that move a name from one xref to another.</summary>
public static class DraftXrefs
{
    /// <summary>Every relation field that holds an xref.</summary>
    public static readonly IReadOnlyList<string> RelationFields = ["person", "spouse", "child", "parent", "family", "from", "husb", "wife", "survivor", "duplicate"];

    /// <summary>The relation fields that name a person the link places.</summary>
    public static readonly IReadOnlyList<string> PersonFields = ["person", "spouse", "child", "parent", "husb", "wife"];

    public static JsonArray Facts(JsonObject draft) => List(draft, "facts");
    public static JsonArray Relations(JsonObject draft) => List(draft, "relations");
    public static JsonArray People(JsonObject draft) => List(draft, "people");

    /// <summary>The array under <paramref name="name"/>, created when absent.</summary>
    public static JsonArray List(JsonObject draft, string name)
    {
        if (draft[name] is JsonArray list) return list;
        list = [];
        draft[name] = list;
        return list;
    }

    public static IEnumerable<JsonObject> Objects(JsonObject draft, string name) =>
        draft[name] is JsonArray list ? list.OfType<JsonObject>() : [];

    public static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    /// <summary>Whether the xref names a new record, such as @NewI1@, rather than one the tree holds.</summary>
    public static bool IsPlaceholder(string? xref) => GedCore.Apply.Placeholder.IsPlaceholder(xref);

    public static bool IsDeclared(JsonObject draft, string xref) => Objects(draft, "people").Any(p => Text(p["xref"]) == xref);

    /// <summary>Whether a fact, relation or existingPeople entry names the xref.</summary>
    public static bool Mentions(JsonObject draft, string xref) =>
        Objects(draft, "facts").Concat(Objects(draft, "corrections")).Any(f => Text(f["record"]) == xref)
        || Objects(draft, "relations").Any(r => Names(r, xref, RelationFields))
        || draft["existingPeople"] is JsonArray existing && existing.Any(x => Text(x) == xref);

    /// <summary>Whether a link the draft adds places the person.</summary>
    public static bool LinkedByRelation(JsonObject draft, string xref) =>
        Objects(draft, "relations").Any(r => !IsRemoval(r) && Names(r, xref, PersonFields));

    public static bool IsRemoval(JsonObject relation) => DraftRelation.RemovalKinds.Contains(Text(relation["kind"]));

    public static bool Names(JsonObject relation, string xref, IEnumerable<string> fields) =>
        fields.Any(field => Text(relation[field]) == xref);

    /// <summary>Renames <paramref name="from"/> to <paramref name="to"/> everywhere the draft names a record.</summary>
    public static void Rewrite(JsonObject draft, string from, string to)
    {
        foreach (var item in Objects(draft, "facts").Concat(Objects(draft, "relations")).Concat(Objects(draft, "corrections")))
            RewriteItem(item, from, to);
        foreach (var person in Objects(draft, "people"))
            if (Text(person["xref"]) == from) person["xref"] = to;
        if (draft["existingPeople"] is JsonArray existing)
        {
            var named = existing.Select(x => Text(x) == from ? to : Text(x)).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
            existing.Clear();
            foreach (string xref in named) existing.Add(xref);
        }
    }

    /// <summary>Renames <paramref name="from"/> to <paramref name="to"/> in one fact's record or one relation's xref fields.</summary>
    public static void RewriteItem(JsonObject item, string from, string to)
    {
        if (Text(item["record"]) == from) item["record"] = to;
        foreach (string field in RelationFields.Where(f => Text(item[f]) == from))
            item[field] = to;
    }

    /// <summary>Removes the array under <paramref name="name"/> when it holds nothing.</summary>
    public static void DropEmpty(JsonObject draft, string name)
    {
        if (draft[name] is JsonArray { Count: 0 }) draft.Remove(name);
    }

    /// <summary>Whether the draft carries commentary anywhere: on a fact, a relation or any of their cites.</summary>
    public static bool HasCommentary(JsonObject draft) =>
        Objects(draft, "facts").Concat(Objects(draft, "relations")).Any(item =>
            Text(item["commentary"]) is not null
            || item["cites"] is JsonArray cites && cites.OfType<JsonObject>().Any(c => Text(c["commentary"]) is not null));
}
