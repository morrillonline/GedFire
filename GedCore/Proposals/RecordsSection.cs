using System.Text;
using System.Text.Json;

namespace GedCore.Proposals;

/// <summary>R5, the records: each changeset names the records it cites, and the proposal lists each once with its verbatim extract.</summary>
internal static class RecordsSection
{
    /// <summary>The records one changeset's section cites, by number, each with its source and page.</summary>
    public static void WriteCited(SectionContext context, StringBuilder markdown)
    {
        if (context.Cited.Count == 0) markdown.AppendLine("(none cited)");
        var rows = context.Records.All.ToDictionary(r => r.Ref, r => r);
        foreach (string r in context.Cited)
        {
            var (_, id, row) = rows[r];
            markdown.AppendLine($"- {r} {id}{(row is { } found && Json.Object(found, "source") is { } source ? $": {SourceLine(source, withClasses: false)}" : "")}");
        }
        markdown.AppendLine();
    }

    /// <summary>Every record the proposal cites, once, with its source, the search that found it, its classes, grades and verbatim extract.</summary>
    public static void WriteAll(RecordIndex records, StringBuilder markdown)
    {
        markdown.AppendLine("## Records").AppendLine();
        if (records.IsEmpty) markdown.AppendLine("(none cited)").AppendLine();
        foreach (var (r, id, row) in records.All)
        {
            var source = row is { } found ? Json.Object(found, "source") : null;
            markdown.AppendLine($"### {r}: {id}").AppendLine();
            if (source is { } s) markdown.AppendLine($"- Source: {SourceLine(s, withClasses: true)}");
            if (row is { } searched && Json.Object(searched, "search") is { } search) SearchLines.Write(search, markdown);
            foreach (string grade in Grades(row)) markdown.AppendLine($"- {grade}");
            markdown.AppendLine().AppendLine("Verbatim extract:").AppendLine();
            foreach (string line in (row is { } extracted ? Json.Text(extracted, "extract") ?? "" : "").ReplaceLineEndings("\n").Split('\n'))
                markdown.AppendLine($"> {line}".TrimEnd());
            markdown.AppendLine();
        }
    }

    static string SourceLine(JsonElement source, bool withClasses)
    {
        var parts = new List<string?>
        {
            Json.Text(source, "name") + (Json.Filled(source, "author") is { } author ? $", by {author}" : ""),
            Json.Filled(source, "locator") ?? "no page (adds to a held citation that has none)",
        };
        if (withClasses)
        {
            parts.Add($"{Json.Text(source, "class")}, {Json.Text(source, "information")}");
            parts.Add((Json.Filled(source, "itemUrl") ?? Json.Filled(source, "url")) is { } url ? $"[online]({url})" : null);
            parts.Add(Json.Filled(source, "accessed") is { } accessed ? $"accessed {accessed}" : null);
        }
        return string.Join(" · ", parts.OfType<string>());
    }

    // The grade of each claim the record supports, and of each text of its extract a changeset cites.
    static IEnumerable<string> Grades(JsonElement? row)
    {
        if (row is not { } found) yield break;
        foreach (var claim in Json.Array(found, "claims")) yield return $"Claim: {Claim(claim)}";
        foreach (var grade in Json.Array(found, "grades"))
            yield return $"Graded QUAY {Json.Number(grade, "quay")}{(Json.Text(grade, "excerpt") is { } excerpt ? $" for \"{EntryText.OneLine(excerpt)}\"" : " for the whole extract")}";
    }

    static string Claim(JsonElement claim)
    {
        string what = Json.Text(claim, "relation") is { } relation
            ? $"{relation} {Json.Text(claim, "person")} with {Json.Text(claim, "other")}"
            : $"{Json.Text(claim, "fact")} on {Json.Text(claim, "record")}: {Value(claim)}";
        var overrides = new[] { Json.Text(claim, "class") is { } c ? $"class {c}" : null, Json.Text(claim, "information") is { } i ? $"information {i}" : null }
            .OfType<string>().ToList();
        string grade = Json.Number(claim, "quay") is { } quay ? $"QUAY {quay}" : "ungraded";
        return $"{what}: {grade}{(overrides.Count > 0 ? $" ({string.Join(", ", overrides)} for this claim)" : "")}";
    }

    static string Value(JsonElement claim)
    {
        var when = new[] { Json.Text(claim, "date"), Json.Text(claim, "place") }.OfType<string>().ToList();
        string? dated = when.Count == 0 ? null : string.Join(" at ", when);
        return Json.Text(claim, "value") is { } value ? (dated is null ? value : $"{value}, {dated}") : dated ?? "no value";
    }
}
