using System.Text.Json;

namespace GedCore.Drafting;

/// <summary>Describes one changeset op in a line of prose, from the op's JSON as the drafter writes it.</summary>
internal static class OpSummary
{
    /// <param name="people">The op's item's "people" declarations, which name the new people its ops create.</param>
    /// <param name="nameOf">The name an xref stands for, added where an op is listed field by field.</param>
    public static string Describe(JsonElement op, JsonElement people = default, Func<string, string?>? nameOf = null)
    {
        string kind = Text(op, "op") ?? "unknown op";
        return kind switch
        {
            "createOrUpdateVital" => $"{(Text(op, "mode") == "add" ? "Add" : "Set")} {Text(op, "fact")} on {Text(op, "record")}: {ValueOf(op)}",
            "createOrUpdateCitation" => $"Cite {Text(op, "fact")} on {Text(op, "record")}{MatchOf(op)}",
            "createOrUpdateSpouse" => $"Link {Text(op, "person")} to spouse {PersonRef(op, "spouse", people)}{FamilyOf(op)}",
            "createOrUpdateChild" => $"Add child {PersonRef(op, "child", people)} to {Text(op, "family")}",
            "createOrUpdateParent" => $"Add {Text(op, "role")} {PersonRef(op, "parent", people)} to {Text(op, "person")}",
            "createOrUpdatePerson" => $"Add the tree's first person, {PersonRef(op, "person", people)}",
            "createOrUpdateNote" => $"{(Has(op, "note") ? "Rewrite" : "Add")} a {(Has(op, "purpose") ? "biography " : "")}note on {Text(op, "record")}{AfterOf(op)}: \"{OneLine(Text(op, "text"))}\"",
            "deleteChild" => $"Remove child {Text(op, "child")} from {Text(op, "family")}",
            "deleteParent" => $"Remove the {Text(op, "role")} of {Text(op, "person")}",
            "deleteVital" => $"Withdraw {Text(op, "fact")} on {Text(op, "record")}{MatchOf(op)}",
            "deleteNote" => $"Delete a note on {(Has(op, "fact") ? $"the {Text(op, "fact")} of " : "")}{Text(op, "record")}: \"{OneLine(Text(op, "note"))}\"",
            _ => $"{kind}: {Fields(op, nameOf)}",
        };
    }

    // Every field as written, so the reviewer sees exactly what a removal or a record edit names.
    static string Fields(JsonElement node, Func<string, string?>? nameOf) =>
        string.Join(", ", node.EnumerateObject()
            .Where(p => p.Name is not ("op" or "findings"))
            .Select(p => $"{p.Name} {Shown(p.Value, nameOf)}"));

    static string Shown(JsonElement value, Func<string, string?>? nameOf) => value.ValueKind switch
    {
        JsonValueKind.String when value.GetString() is { Length: > 2 } xref && xref[0] == '@' && xref[^1] == '@' =>
            nameOf?.Invoke(xref) is { } name ? $"{xref} ({name})" : xref,
        JsonValueKind.String => $"\"{OneLine(value.GetString())}\"",
        JsonValueKind.Object => $"{{{Fields(value, nameOf)}}}",
        JsonValueKind.Array => $"[{string.Join("; ", value.EnumerateArray().Select(v => Shown(v, nameOf)))}]",
        _ => value.GetRawText(),
    };

    /// <summary>The distinct grades of the citations an op carries, lowest first.</summary>
    public static IReadOnlyList<int> Quays(JsonElement op) =>
        [.. Citations(op).Select(c => c.TryGetProperty("quay", out var q) && q.TryGetInt32(out int grade) ? grade : (int?)null)
            .OfType<int>().Distinct().Order()];

    /// <summary>The author's commentary on each citation the op carries, each naming the source and page it follows.</summary>
    public static IReadOnlyList<string> Commentaries(JsonElement op) =>
        [.. Citations(op).Where(c => Text(c, "commentary") is not null).Select(c => Text(c, "source") == DraftReferences.Void
            ? $"Commentary citing no source: \"{Text(c, "commentary")}\""
            : $"Commentary on {Text(c, "source")}{(Text(c, "page") is { } page ? $", {page}" : "")}: \"{Text(c, "commentary")}\"")];

    // The citations of the fact or note the op writes, and of the family a relationship op links.
    static IEnumerable<JsonElement> Citations(JsonElement op) =>
        new[] { "citations", "familyCitations" }
            .Where(key => op.TryGetProperty(key, out var many) && many.ValueKind == JsonValueKind.Array)
            .SelectMany(key => op.GetProperty(key).EnumerateArray());

    static string ValueOf(JsonElement op) => PayloadOf(op) ?? "no value";

    static string MatchOf(JsonElement op) =>
        op.TryGetProperty("match", out var match) && match.ValueKind == JsonValueKind.Object && PayloadOf(match) is { } selected
            ? $" ({selected})"
            : "";

    // "yeoman, 1783 at Salisbury": the value, then the date and place.
    static string? PayloadOf(JsonElement fields)
    {
        var when = new[] { Text(fields, "date"), Text(fields, "place") }.OfType<string>().ToList();
        string? dated = when.Count == 0 ? null : string.Join(" at ", when);
        return Text(fields, "value") is { } value ? (dated is null ? value : $"{value}, {dated}") : dated;
    }

    static string FamilyOf(JsonElement op) => Text(op, "family") is { } family ? $" in {family}" : "";

    // A note's place is shown by the start of the note it follows.
    static string AfterOf(JsonElement op)
    {
        if (Text(op, "after") is not { } after) return "";
        string flat = OneLine(after);
        return $", after \"{(flat.Length <= 40 ? flat : flat[..40].TrimEnd() + "…")}\"";
    }

    // A new person is named by xref and declared in the item's people.
    static string PersonRef(JsonElement op, string field, JsonElement people)
    {
        if (Text(op, field) is not { } xref) return "unknown";
        var declared = people.ValueKind == JsonValueKind.Array
            ? people.EnumerateArray().FirstOrDefault(p => Text(p, "xref") == xref)
            : default;
        return Text(declared, "name") is { } declaredName ? $"{declaredName} ({xref})" : xref;
    }

    static bool Has(JsonElement op, string field) => op.TryGetProperty(field, out _);

    static string OneLine(string? text) => string.Join(' ', (text ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    static string? Text(JsonElement node, string field) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
