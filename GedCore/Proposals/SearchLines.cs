using System.Text;
using System.Text.Json;

namespace GedCore.Proposals;

/// <summary>A search as it was run, one line per part: what the reviewer needs to know it need not be repeated.</summary>
internal static class SearchLines
{
    public static void Write(JsonElement search, StringBuilder markdown)
    {
        var filters = Json.Strings(search, "filters");
        markdown.AppendLine($"- Query: {Json.Text(search, "query")}");
        markdown.AppendLine($"- Filters: {(filters.Count == 0 ? "none" : string.Join("; ", filters))}");
        markdown.AppendLine($"- Hits: {Json.Number(search, "hits")}");
        if (Json.Object(search, "coverage") is { } coverage)
            markdown.AppendLine($"- Coverage: {Json.Text(coverage, "place")}, {Json.Number(coverage, "from")}–{Json.Number(coverage, "to")}");
        markdown.AppendLine($"- Spellings: {string.Join(", ", Json.Strings(search, "spellings"))}");
    }
}
