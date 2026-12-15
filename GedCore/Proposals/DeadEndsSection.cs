using System.Text;
using GedCore.Drafting;

namespace GedCore.Proposals;

/// <summary>The searches that found nothing, shown to the reviewer as negative evidence; none of them is in any changeset.</summary>
internal static class DeadEndsSection
{
    public static void Write(IReadOnlyList<DraftFinding> deadEnds, StringBuilder markdown)
    {
        if (deadEnds.Count == 0) return;
        markdown.AppendLine("## Searches that found nothing").AppendLine();
        foreach (var deadEnd in deadEnds)
        {
            var search = deadEnd.Search!;
            markdown.AppendLine($"### {deadEnd.Id}").AppendLine();
            markdown.AppendLine($"- Source: {deadEnd.Source.Name}");
            markdown.AppendLine($"- Query: {search.Query}");
            markdown.AppendLine($"- Filters: {(search.Filters.Count == 0 ? "none" : string.Join("; ", search.Filters))}");
            markdown.AppendLine($"- Hits: {search.Hits}");
            markdown.AppendLine($"- Coverage: {search.Coverage.Place}, {search.Coverage.From}–{search.Coverage.To}");
            markdown.AppendLine($"- Spellings: {string.Join(", ", search.Spellings)}");
            markdown.AppendLine($"- Accessed: {deadEnd.Source.Accessed}");
            markdown.AppendLine().AppendLine("Results page:").AppendLine();
            foreach (string line in deadEnd.Extract.ReplaceLineEndings("\n").Split('\n'))
                markdown.AppendLine($"> {line}".TrimEnd());
            markdown.AppendLine();
        }
    }
}
