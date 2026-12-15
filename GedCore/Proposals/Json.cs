using System.Text.Json;

namespace GedCore.Proposals;

/// <summary>Reads a changeset's JSON for the proposal: absent and mistyped fields read as nothing, never as an error.</summary>
internal static class Json
{
    public static string? Text(JsonElement node, string field) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>The text, or null when it is absent or empty.</summary>
    public static string? Filled(JsonElement node, string field) => Text(node, field) is { Length: > 0 } text ? text : null;

    public static int? Number(JsonElement node, string field) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(field, out var value) && value.TryGetInt32(out int number)
            ? number
            : null;

    public static JsonElement? Object(JsonElement node, string field) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.Object
            ? value
            : null;

    public static IEnumerable<JsonElement> Array(JsonElement node, string field) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(field, out var array) && array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray()
            : [];

    public static List<string> Strings(JsonElement node, string field) =>
        [.. Array(node, field).Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!)];

    public static bool Has(JsonElement node, string field) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(field, out var value) && value.ValueKind != JsonValueKind.Null;

    /// <summary>The value as compact JSON with every object's keys in order, so that two spellings of one value compare equal.</summary>
    public static string Canonical(JsonElement? value)
    {
        if (value is not { } node) return "null";
        return node.ValueKind switch
        {
            JsonValueKind.Object => "{" + string.Join(",", node.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => JsonSerializer.Serialize(p.Name) + ":" + Canonical(p.Value))) + "}",
            JsonValueKind.Array => "[" + string.Join(",", node.EnumerateArray().Select(item => Canonical(item))) + "]",
            JsonValueKind.Undefined => "null",
            _ => node.GetRawText(),
        };
    }
}
