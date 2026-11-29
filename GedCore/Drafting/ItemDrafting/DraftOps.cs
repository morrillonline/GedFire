using System.Text.Json.Nodes;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>Shapes shared by every kind of drafted op.</summary>
internal static class DraftOps
{
    /// <summary>Names the findings an op rests on, so a proposal can present the evidence behind each operation.</summary>
    public static JsonObject Backed(JsonObject op, IEnumerable<string> findingIds)
    {
        var ids = findingIds.Distinct().ToList();
        if (ids.Count > 0) op["findings"] = new JsonArray([.. ids.Select(id => (JsonNode)id)]);
        return op;
    }

    public static void AttachCitations(JsonObject op, List<JsonNode> cites, string key = "citations")
    {
        if (cites.Count > 0) op[key] = new JsonArray([.. cites]);
    }

    public static JsonNode CommentaryCitation(string text) =>
        new JsonObject { ["source"] = DraftReferences.Void, ["commentary"] = text };

    /// <summary>A citation op on one fact instance, selected by date and place when given.</summary>
    public static JsonObject CitationOp(string record, string tag, string? date, string? place)
    {
        var op = new JsonObject { ["op"] = "createOrUpdateCitation", ["record"] = record, ["fact"] = tag };
        if (date is not null || place is not null)
        {
            var match = new JsonObject();
            if (date is not null) match["date"] = date;
            if (place is not null) match["place"] = place;
            op["match"] = match;
        }
        return op;
    }

    public static string Describe(string? date, string? place, string? value) =>
        value ?? (date is not null && place is not null ? $"{date} at {place}" : date ?? place ?? "no value");
}
