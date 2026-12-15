using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Drafting;

namespace GedCore.Correlation;

/// <summary>
/// Reads an entry's argumentEdits: the changes to single parts of the argument a finding holds. Each fault is named by its
/// path; an anchor or exclusion is held to the argument's own shapes.
/// </summary>
internal sealed class ArgumentEditsReader(List<string> errors)
{
    public static readonly IReadOnlyList<string> Keys = ["anchors", "addAnchors", "exclusions", "addExclusions", "identity", "cautions", "difficulty"];

    delegate IReadOnlyList<string> Check(JsonElement value, string path);

    public ArgumentEdits? Read(JsonElement entry, string path)
    {
        if (!entry.TryGetProperty("argumentEdits", out var edits) || edits.ValueKind == JsonValueKind.Null) return null;
        string at = $"{path}.argumentEdits";
        if (edits.ValueKind != JsonValueKind.Object || !edits.EnumerateObject().Any())
        {
            errors.Add($"{at} must be a non-empty object of {string.Join(", ", Keys)}.");
            return null;
        }
        foreach (var key in edits.EnumerateObject().Select(p => p.Name).Where(k => !Keys.Contains(k)))
            errors.Add($"{at}.{key} is not a recognized field; accepted fields: {string.Join(", ", Keys)}.");

        return new ArgumentEdits
        {
            Anchors = ReadIndexed(edits, "anchors", at, FindingArgumentReader.AnchorErrors),
            AddAnchors = ReadAdded(edits, "addAnchors", at, FindingArgumentReader.AnchorErrors),
            Exclusions = ReadIndexed(edits, "exclusions", at, FindingArgumentReader.ExclusionErrors),
            AddExclusions = ReadAdded(edits, "addExclusions", at, FindingArgumentReader.ExclusionErrors),
            Fields = ReadFields(edits, at),
        };
    }

    // identity is rewritten, never removed; cautions and difficulty may be removed with null.
    JsonObject ReadFields(JsonElement edits, string at)
    {
        var fields = new JsonObject();
        foreach (var field in edits.EnumerateObject().Where(p => p.Name is "identity" or "cautions" or "difficulty"))
        {
            if (FieldFault(field.Name, field.Value) is { } fault) errors.Add($"{at}.{field.Name} {fault}.");
            else fields[field.Name] = JsonNode.Parse(field.Value.GetRawText());
        }
        return fields;
    }

    static string? FieldFault(string name, JsonElement value)
    {
        bool removed = value.ValueKind == JsonValueKind.Null;
        return name switch
        {
            "identity" when !EditFields.IsLine(value) => "must be one line saying how the identity was resolved; it cannot be removed",
            "cautions" when !removed && !EditFields.IsLine(value) => "must be one line, or null to remove it",
            "difficulty" when !removed && !IsDifficulty(value) => "must be low, medium or high, or null to remove it",
            _ => null,
        };
    }

    static bool IsDifficulty(JsonElement value) => value.ValueKind == JsonValueKind.String && value.GetString() is "low" or "medium" or "high";

    // A list's elements by their index as read: a value replaces the element, null removes it.
    List<IndexedEdit> ReadIndexed(JsonElement edits, string name, string path, Check check)
    {
        var read = new List<IndexedEdit>();
        if (!edits.TryGetProperty(name, out var map) || map.ValueKind == JsonValueKind.Null) return read;
        if (map.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{path}.{name} must be an object mapping an index into argument.{name} to its replacement, or null to remove it.");
            return read;
        }
        foreach (var property in map.EnumerateObject())
        {
            string at = $"{path}.{name}[\"{property.Name}\"]";
            if (!int.TryParse(property.Name, out int index) || index < 0 || index.ToString() != property.Name)
                errors.Add($"{at}: the key must be an index into argument.{name}.");
            else if (property.Value.ValueKind == JsonValueKind.Null)
                read.Add(new IndexedEdit(index, null));
            else if (Checked(property.Value, at, check) is { } value)
                read.Add(new IndexedEdit(index, value));
        }
        return read;
    }

    List<JsonNode> ReadAdded(JsonElement edits, string name, string path, Check check)
    {
        if (!edits.TryGetProperty(name, out var list) || list.ValueKind == JsonValueKind.Null) return [];
        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0)
        {
            errors.Add($"{path}.{name} must be a non-empty array.");
            return [];
        }
        return [.. list.EnumerateArray().Select((item, index) => Checked(item, $"{path}.{name}[{index}]", check)).OfType<JsonNode>()];
    }

    JsonNode? Checked(JsonElement value, string at, Check check)
    {
        var faults = check(value, at);
        errors.AddRange(faults);
        return faults.Count == 0 ? JsonNode.Parse(value.GetRawText()) : null;
    }
}
