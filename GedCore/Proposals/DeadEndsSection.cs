using System.Text;
using System.Text.Json;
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
            markdown.AppendLine($"### {deadEnd.Id}").AppendLine();
            markdown.AppendLine($"- Source: {deadEnd.Source.Name}");
            SearchLines.Write(JsonSerializer.SerializeToElement(deadEnd.SearchJson), markdown);
            markdown.AppendLine($"- Accessed: {deadEnd.Source.Accessed}");
            markdown.AppendLine().AppendLine("Results page:").AppendLine();
            foreach (string line in deadEnd.Extract.ReplaceLineEndings("\n").Split('\n'))
                markdown.AppendLine($"> {line}".TrimEnd());
            markdown.AppendLine();
        }
    }
}
