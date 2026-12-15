using System.Text;
using System.Text.Json;

namespace GedCore.Proposals;

/// <summary>
/// R4, the identity: why this person and not a same-named rival, from the arguments the changeset's findings carry. Each
/// anchor, rival, survey and caution is stated once per changeset however many findings repeat it, and marked with the
/// records that state it.
/// </summary>
internal static class IdentitySection
{
    const string NoneRecorded = "(none recorded)";

    static readonly string[] Difficulties = ["low", "medium", "high"];

    /// <param name="findings">The findings-table rows whose arguments the section states.</param>
    public static void Write(SectionContext context, IReadOnlyList<JsonElement> findings, StringBuilder markdown)
    {
        var argued = findings.Select(f => (Id: Json.Text(f, "id")!, Argument: Json.Object(f, "argument")))
            .Where(f => f.Argument is not null).Select(f => (f.Id, Argument: f.Argument!.Value)).ToList();

        Section(markdown, "Why him", argued.SelectMany(a => Anchors(context, a.Id, a.Argument)));
        Section(markdown, "Why not others", argued.SelectMany(a => Rivals(context, a.Id, a.Argument)));
        Section(markdown, "Conflicts and cautions",
            argued.Where(a => Json.Filled(a.Argument, "cautions") is not null).Select(a => (Json.Text(a.Argument, "cautions")!, Ref(context, a.Id))));
        markdown.AppendLine("#### Difficulty").AppendLine().AppendLine(HardestOf(argued.Select(a => a.Argument))).AppendLine();
    }

    // A line several findings state is stated once, marked with every record that states it.
    static void Section(StringBuilder markdown, string heading, IEnumerable<(string Text, string Ref)> lines)
    {
        var distinct = lines.GroupBy(l => l.Text, StringComparer.Ordinal).ToList();
        markdown.AppendLine($"#### {heading}").AppendLine();
        if (distinct.Count == 0) markdown.AppendLine(NoneRecorded);
        foreach (var line in distinct)
            markdown.AppendLine($"- {line.Key} [{string.Join(", ", line.Select(l => l.Ref).Distinct())}]");
        markdown.AppendLine();
    }

    // The hardest difficulty any finding states; a finding that states none counts as low.
    static string HardestOf(IEnumerable<JsonElement> arguments) =>
        Difficulties[arguments.Select(a => Array.IndexOf(Difficulties, Json.Text(a, "difficulty")?.ToLowerInvariant())).DefaultIfEmpty(0).Max(rank => Math.Max(0, rank))];

    // A string anchor prints as written; an object anchor as its class, then its sentence.
    static IEnumerable<(string, string)> Anchors(SectionContext context, string id, JsonElement argument)
    {
        foreach (var anchor in Json.Array(argument, "anchors"))
        {
            if (anchor.ValueKind == JsonValueKind.String) yield return (anchor.GetString()!, Ref(context, id));
            else if (Json.Text(anchor, "class") is { } cls && Json.Text(anchor, "text") is { } text)
                yield return ($"{cls} {text}", Ref(context, Json.Text(anchor, "finding") ?? id));
        }
    }

    static IEnumerable<(string, string)> Rivals(SectionContext context, string id, JsonElement argument)
    {
        if (Json.Filled(argument, "identity") is { } identity) yield return (identity, Ref(context, id));
        foreach (var exclusion in Json.Array(argument, "exclusions"))
            yield return (Exclusion(exclusion), Ref(context, Json.Text(exclusion, "finding") ?? id));
    }

    static string Exclusion(JsonElement exclusion)
    {
        string by = (Json.Text(exclusion, "fact") ?? Contradiction(exclusion)) is { } fact ? $" by {fact}" : "";
        return $"{Who(exclusion) ?? "A rival"} is excluded{by}.";
    }

    static string? Contradiction(JsonElement exclusion) =>
        Json.Object(exclusion, "contradiction") is { } c ? $"{Json.Text(c, "field")}: record {Json.Text(c, "record")}, tree {Json.Text(c, "tree")}" : null;

    static string? Who(JsonElement node) => (Json.Text(node, "name"), Json.Text(node, "xref")) switch
    {
        ({ } name, { } xref) => $"{name} ({xref})",
        ({ } name, null) => name,
        (null, { } xref) => xref,
        _ => null,
    };

    // A finding the changeset carries is named by its record number; any other by its id.
    static string Ref(SectionContext context, string id) =>
        context.Changeset.Findings.TryGetValue(id, out var row) ? context.Cite(id, row) : $"finding {id}";
}
