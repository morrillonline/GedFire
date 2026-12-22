using System.Text;
using System.Text.RegularExpressions;

namespace GedCore.Proposals;

/// <summary>
/// R2, the family page lines the changeset adds or rewords, then its notes and footnote commentary as the family page
/// prints them: each note as the body paragraphs it
/// becomes with its footnotes, each commentary as the footnote line after its source, each comment citing no source, and
/// each note withdrawn. The reviewer asks of every sentence whether a Register-style compiled genealogy would print it.
/// </summary>
internal static partial class PrintedPageSection
{
    public static void Write(SectionContext context, StringBuilder markdown)
    {
        WriteFacts(context.Changeset.Printed, markdown);
        var lines = context.Shown.SelectMany(claim => Lines(context, claim)).ToList();
        if (lines.Count == 0)
            markdown.AppendLine("The changeset writes no note and no commentary.").AppendLine();
        else
            WriteBlock(lines, markdown);
    }

    static void WriteFacts(IReadOnlyList<PrintedBlock>? blocks, StringBuilder markdown)
    {
        if (blocks is null) return;
        if (blocks.Count == 0)
        {
            markdown.AppendLine("No family page gains or rewords a fact.").AppendLine();
            return;
        }
        WriteBlock(blocks.SelectMany(b => b.Lines.Select(line => $"  {line}").Prepend($"{b.Heading}:")), markdown);
    }

    static void WriteBlock(IEnumerable<string> lines, StringBuilder markdown)
    {
        markdown.AppendLine("```text");
        foreach (string line in lines) markdown.AppendLine(line);
        markdown.AppendLine("```").AppendLine();
    }

    static IEnumerable<string> Lines(SectionContext context, ProposalClaim claim)
    {
        if (claim.Kind == "createOrUpdateNote")
        {
            var paragraphs = Paragraphs().Split(Json.Text(claim.Op, "text") ?? "").Where(p => p.Trim().Length > 0).ToList();
            yield return $"Body of {context.Name(claim.Record)} ({claim.Record}), {(paragraphs.Count == 1 ? "paragraph" : $"{paragraphs.Count} paragraphs")}:";
            foreach (string paragraph in paragraphs) yield return $"  \"{EntryText.OneLine(paragraph)}\"";
            foreach (string footnote in Footnotes(context, [.. claim.Citations])) yield return footnote;
            yield break;
        }
        if (claim.Kind == "deleteNote")
        {
            yield return $"Note withdrawn from {context.Name(claim.Record)} ({claim.Record}): \"{EntryText.OneLine(Json.Text(claim.Op, "note"))}\"";
            yield break;
        }
        foreach (var set in claim.Citations.GroupBy(c => c.On))
        {
            var cited = set.Where(c => !c.IsVoid).ToList();
            if (cited.Any(c => c.Commentary is not null))
            {
                yield return $"Footnote commentary, {set.Key}:";
                foreach (string footnote in Footnotes(context, cited)) yield return footnote;
            }
            foreach (var comment in set.Where(c => c.IsVoid && c.Commentary is not null))
            {
                yield return $"Comment citing no source, on {set.Key}:";
                yield return $"  \"{EntryText.OneLine(comment.Commentary)}\"";
            }
        }
    }

    static IEnumerable<string> Footnotes(SectionContext context, IReadOnlyList<ClaimCitation> citations) =>
        citations.Select((c, i) =>
        {
            string source = string.Join(", ", new[] { context.Names.Source(c.Source, context.Changeset), c.Page }.OfType<string>());
            return $"  [{i + 1}] {source}{(c.Commentary is { } text ? $" — {EntryText.OneLine(text)}" : "")}";
        });

    [GeneratedRegex(@"\n[ \t]*\n+")]
    private static partial Regex Paragraphs();
}
