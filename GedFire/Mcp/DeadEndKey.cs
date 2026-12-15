using System.Text.Json;
using System.Text.RegularExpressions;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The record key of a dead end: the search itself, so the same search,
// however it was spaced or its filters ordered, always has the same id.
// ---------------------------------------------------------------------------

public static partial class DeadEndKey
{
    /// <summary>
    /// "dead-end|" + source.name + "|" + query + "|" + the filters sorted and joined by ";", each part trimmed, its runs of
    /// spaces made one and its letters lower case. A part the draft lacks counts as empty; validation refuses that draft.
    /// </summary>
    public static string Of(JsonElement draft)
    {
        string name = Normal(Text(Member(draft, "source"), "name"));
        var search = Member(draft, "search");
        string query = Normal(Text(search, "query"));
        IEnumerable<string> filters = Member(search, "filters") is { ValueKind: JsonValueKind.Array } list
            ? list.EnumerateArray().Select(f => Normal(f.ValueKind == JsonValueKind.String ? f.GetString() : null)).Order(StringComparer.Ordinal)
            : [];
        return $"dead-end|{name}|{query}|{string.Join(";", filters)}";
    }

    static JsonElement Member(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    static string? Text(JsonElement element, string name) =>
        Member(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    static string Normal(string? part) => Spaces().Replace((part ?? "").Trim(), " ").ToLowerInvariant();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
