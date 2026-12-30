using System.Text;
using GedCore.Drafting;

namespace GedCore.Proposals;

/// <summary>R3, the claims: one row per fact, link, note or removal the changeset writes, with the records behind it and their grades.</summary>
internal static class ClaimsSection
{
    /// <param name="unchanged">In a fix pass, the claims the denied review accepted, named by number only.</param>
    public static void Write(SectionContext context, StringBuilder markdown, IReadOnlyList<ProposalClaim> unchanged)
    {
        markdown.AppendLine("| # | Claim | Records (QUAY) |").AppendLine("|---|---|---|");
        foreach (var claim in context.Shown)
        {
            var records = claim.Citations.Where(c => !c.IsVoid).Select(c => $"{context.RefsOf(claim, c)} ({c.Quay?.ToString() ?? "—"})").Distinct().ToList();
            markdown.AppendLine($"| C{claim.Number} | {EntryText.Cell(OpSummary.Describe(claim.Op, context.Changeset.Declarations, context.NameOf))} | {EntryText.Cell(records.Count > 0 ? string.Join(", ", records) : "—")} |");
        }
        if (unchanged.Count > 0) markdown.AppendLine($"| {Ranges(unchanged)} | unchanged since the denied review | |");
        markdown.AppendLine();
    }

    /// <summary>Claim numbers as runs: "C1–C3, C5".</summary>
    public static string Ranges(IEnumerable<ProposalClaim> claims)
    {
        var runs = new List<(int From, int To)>();
        foreach (int n in claims.Select(c => c.Number).Order())
        {
            if (runs.Count > 0 && runs[^1].To == n - 1) runs[^1] = (runs[^1].From, n);
            else runs.Add((n, n));
        }
        return string.Join(", ", runs.Select(r => r.From == r.To ? $"C{r.From}" : $"C{r.From}–C{r.To}"));
    }
}
