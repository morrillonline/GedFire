using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace GedCore.Drafting;

/// <summary>
/// Reads the identity argument a finding carries: why this person and not a same-named rival. It checks each field's shape
/// and the rules an argument meets on its own: at least one anchor, the survey, and for each excluded rival what excludes it.
/// Whether the reasoning is right is the author's to say; the argument is returned exactly as given so it can be carried into
/// the changeset. <see cref="ArgumentRules"/> adds the rules that need the draft or the document.
/// </summary>
public static partial class FindingArgumentReader
{
    delegate IEnumerable<string> Shape(JsonElement value, string path);

    sealed record Field(string Name, Shape Shape, bool Required = false);

    /// <summary>The anchor classes: a stated relationship to a matched person, a household that maps onto a family, a spouse's name with one party known, and name, place and date alone.</summary>
    public static readonly IReadOnlyList<string> AnchorClasses = ["A1", "A2", "A3", "A4"];

    /// <summary>The fields a contradiction names, as match_record reports them.</summary>
    public static readonly IReadOnlyList<string> ContradictionFields = ["sex", "birthYear", "deathYear", "eventYear", "birthPlace", "spouse", "parent", "recordPerson", "recordDeathYear", "aliveAfter", "minAge", "estimatedBirth"];

    static readonly Shape Text = (value, path) =>
        value.ValueKind == JsonValueKind.String ? [] : [$"{path} must be a string."];

    static readonly Shape Line = (value, path) =>
        value.ValueKind != JsonValueKind.String ? [$"{path} must be a string."]
        : value.GetString()!.Trim().Length == 0 ? [$"{path} must not be empty."]
        : value.GetString()!.IndexOfAny(['\r', '\n']) >= 0 ? [$"{path} must be one line, with no line break."]
        : [];

    static readonly Shape Xref = (value, path) =>
        value.ValueKind == JsonValueKind.String && XrefPattern().IsMatch(value.GetString()!) ? [] : [$"{path} must be an xref such as \"@I9@\"."];

    static readonly Shape Anchor = (value, path) => value.ValueKind == JsonValueKind.String
        ? []
        : Fields(new("class", OneOf(AnchorClasses), Required: true), new("text", Line, Required: true), new("finding", Text))(value, path);

    static readonly Shape Contradiction = Fields(
        new("field", OneOf(ContradictionFields), Required: true), new("record", Text, Required: true), new("tree", Text, Required: true));

    static readonly Shape Exclusion = (value, path) =>
    {
        var problems = Fields(
            new("xref", Xref, Required: true), new("name", Text), new("contradiction", Contradiction), new("fact", Line), new("finding", Text))(value, path).ToList();
        if (value.ValueKind == JsonValueKind.Object && !Present(value, "contradiction") && !Present(value, "fact"))
            problems.Add($"{path} needs a contradiction or a fact: what the rival's own record holds that the record contradicts.");
        return problems;
    };

    static readonly Shape Argument = Fields(
        new("anchors", ListOf(Anchor)),
        new("identity", Text),
        new("exclusions", ListOf(Exclusion)),
        new("cautions", Text),
        new("difficulty", OneOf(["low", "medium", "high"], ignoreCase: true)));

    /// <summary>The argument as given, or null when <paramref name="argument"/> is absent or invalid; each problem is added to <paramref name="errors"/> under <paramref name="path"/>.</summary>
    public static JsonObject? Read(JsonElement argument, string path, List<string> errors)
    {
        var problems = Argument(argument, path).ToList();
        if (argument.ValueKind == JsonValueKind.Object) problems.AddRange(Substance(argument, path));
        errors.AddRange(problems);
        return problems.Count == 0 ? JsonNode.Parse(argument.GetRawText())!.AsObject() : null;
    }

    /// <summary>The problems in one anchor given on its own: a sentence, or a classed object.</summary>
    public static IReadOnlyList<string> AnchorErrors(JsonElement anchor, string path) =>
        anchor.ValueKind is JsonValueKind.String or JsonValueKind.Object ? [.. Anchor(anchor, path)] : [$"{path} must be a sentence or an object {{class, text}}."];

    /// <summary>The problems in one exclusion given on its own.</summary>
    public static IReadOnlyList<string> ExclusionErrors(JsonElement exclusion, string path) => [.. Exclusion(exclusion, path)];

    // An argument says why this person (an anchor) and how the identity was resolved (the survey); a wrong shape is reported once, by its shape.
    static IEnumerable<string> Substance(JsonElement argument, string path)
    {
        if (!Present(argument, "anchors") || argument.GetProperty("anchors") is { ValueKind: JsonValueKind.Array } anchors && anchors.GetArrayLength() == 0)
            yield return $"{path}.anchors must list at least one anchor: why this person is the one the record names.";
        if (!Present(argument, "identity") || argument.GetProperty("identity") is { ValueKind: JsonValueKind.String } identity && identity.GetString()!.Trim().Length == 0)
            yield return $"{path}.identity must say how the identity was resolved, such as the find_person or match_record survey.";
    }

    static bool Present(JsonElement value, string name) => value.TryGetProperty(name, out var field) && field.ValueKind != JsonValueKind.Null;

    static Shape Fields(params Field[] accepted) => (value, path) =>
    {
        if (value.ValueKind != JsonValueKind.Object) return [$"{path} must be an object."];
        var names = accepted.Select(a => a.Name).ToList();
        var unknown = value.EnumerateObject().Where(p => !names.Contains(p.Name))
            .Select(p => $"{path}.{p.Name} is not a recognized field; accepted fields: {string.Join(", ", names)}.");
        var missing = accepted.Where(a => a.Required && !Present(value, a.Name)).Select(a => $"{path}.{a.Name} is required.");
        var invalid = accepted.Where(a => Present(value, a.Name)).SelectMany(a => a.Shape(value.GetProperty(a.Name), $"{path}.{a.Name}"));
        return unknown.Concat(missing).Concat(invalid);
    };

    static Shape ListOf(Shape item) => (value, path) =>
        value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().SelectMany((element, index) => item(element, $"{path}[{index}]"))
            : [$"{path} must be an array."];

    static Shape OneOf(IReadOnlyList<string> allowed, bool ignoreCase = false) => (value, path) =>
        value.ValueKind == JsonValueKind.String
        && allowed.Contains(value.GetString()!, ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
            ? []
            : [$"{path} must be one of {string.Join(", ", allowed)}."];

    [GeneratedRegex("^@[^@]+@$")]
    private static partial Regex XrefPattern();
}