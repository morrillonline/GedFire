using System.Text.Json;
using GedCore.Drafting;

namespace GedCore.Correlation;

/// <summary>
/// The fields a correction may set on a draft fact and on the draft's source, each with the rule its value meets. A null
/// value removes a field, except one the finding cannot stand without.
/// </summary>
internal static class EditFields
{
    /// <param name="Accepts">Whether a value that is not null may be written.</param>
    /// <param name="Fault">What to say of a value that may not, completing "{path}.{name} …".</param>
    /// <param name="Removable">Whether null may remove the field.</param>
    public sealed record Rule(Func<JsonElement, bool> Accepts, string Fault, bool Removable = true);

    const string OrRemove = ", or null to remove it";

    static readonly Rule Reason = new(IsLine, "must be the reason" + OrRemove);
    static readonly Rule Text = new(IsText, "must be a non-blank string" + OrRemove);
    static readonly Rule Xref = new(IsXref, "must be an xref such as \"@I1@\"" + OrRemove);

    static readonly Rule Commentary = new(IsLine, "must be one paragraph of text, with no line break" + OrRemove);

    static readonly Rule Quay = new(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int quay) && quay is >= 0 and <= 3, "must be an integer from 0 to 3" + OrRemove);

    public static readonly IReadOnlyDictionary<string, Rule> Fact = new Dictionary<string, Rule>(StringComparer.Ordinal)
    {
        ["replaceHeld"] = Reason,
        ["withdraw"] = Reason,
        ["citeOnly"] = new(v => v.ValueKind is JsonValueKind.True or JsonValueKind.False, "must be true, false or null"),
        ["replacedCitations"] = new(v => v.ValueKind == JsonValueKind.String && v.GetString() is "keep" or "drop", "must be keep, drop or null"),
        ["commentary"] = Commentary,
        ["quay"] = Quay,
        ["class"] = OneOf(DraftFindingReader.SourceClasses),
        ["information"] = OneOf(DraftFindingReader.InformationClasses),
        ["excerpt"] = Text,
        ["date"] = Text,
        ["place"] = Text,
        ["value"] = Text,
        ["record"] = Required(Xref),
    };

    /// <summary>What a correction may set on a draft relation, beside its cites.</summary>
    public static readonly IReadOnlyDictionary<string, Rule> Relation = new Dictionary<string, Rule>(StringComparer.Ordinal)
    {
        ["commentary"] = Commentary,
        ["quay"] = Required(Quay),
    };

    /// <summary>What a correction may set on one cite of a fact or relation.</summary>
    public static readonly IReadOnlyDictionary<string, Rule> Cite = new Dictionary<string, Rule>(StringComparer.Ordinal)
    {
        ["commentary"] = Commentary,
    };

    public static readonly IReadOnlyDictionary<string, Rule> Source = new Dictionary<string, Rule>(StringComparer.Ordinal)
    {
        ["class"] = Required(OneOf(DraftFindingReader.SourceClasses)),
        ["information"] = Required(OneOf(DraftFindingReader.InformationClasses)),
        ["author"] = Text,
        ["publication"] = Text,
        ["locator"] = Text,
        ["accessed"] = Text,
        ["itemUrl"] = Text,
        ["itemTitle"] = Text,
        ["name"] = Required(Text),
        ["ref"] = Xref,
    };

    /// <summary>Why the field cannot be written, completing "{path}.{name} …", or null when it can.</summary>
    public static string? Fault(IReadOnlyDictionary<string, Rule> fields, string name, JsonElement value)
    {
        if (!fields.TryGetValue(name, out var rule)) return $"is not a recognized field; accepted fields: {string.Join(", ", fields.Keys)}";
        if (value.ValueKind == JsonValueKind.Null) return rule.Removable ? null : rule.Fault;
        return rule.Accepts(value) ? null : rule.Fault;
    }

    public static bool IsLine(JsonElement value) => IsText(value) && value.GetString()!.IndexOfAny(['\r', '\n']) < 0;

    static Rule OneOf(IReadOnlyList<string> allowed) =>
        new(v => v.ValueKind == JsonValueKind.String && allowed.Contains(v.GetString()!.ToLowerInvariant().Replace('_', ' ')),
            $"must be one of {string.Join(", ", allowed)}" + OrRemove);

    // A field the finding cannot stand without is set, never removed.
    static Rule Required(Rule rule) => rule with { Fault = rule.Fault.Replace(OrRemove, "; it cannot be removed"), Removable = false };

    static bool IsText(JsonElement value) => value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString());

    static bool IsXref(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && value.GetString()!.Trim() is { Length: > 2 } xref && xref[0] == '@' && xref[^1] == '@' && !xref[1..^1].Contains('@');
}
