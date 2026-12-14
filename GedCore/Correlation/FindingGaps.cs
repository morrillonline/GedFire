using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace GedCore.Correlation;

/// <summary>
/// Recomputes a finding's draftGaps after a correlation edit: a gap naming a placeholder the edit settled is closed, the
/// edit's settleGaps close and its openGaps open, and the gaps the tree decides are computed afresh.
/// </summary>
public static partial class FindingGaps
{
    /// <param name="settled">The placeholders the edit bound, dropped or linked by a relation.</param>
    /// <param name="renamed">The placeholders the edit renamed, so a gap follows the new name.</param>
    /// <param name="treeGaps">The gaps the tree decides for the edited draft; null for a finding ruled unmatched.</param>
    /// <param name="again">The finding was already correlated, so a settleGaps entry an earlier run closed is not a fault.</param>
    /// <returns>The faults: each settleGaps entry the finding does not hold.</returns>
    public static IReadOnlyList<string> Refresh(
        JsonObject file, CorrelationEntry entry, IReadOnlySet<string> settled, IReadOnlyList<XrefPair> renamed,
        IReadOnlyList<string>? treeGaps, bool again = false)
    {
        var gaps = file["draftGaps"] is JsonArray held ? held.Select(DraftXrefs.Text).OfType<string>().ToList() : [];
        gaps = [.. gaps.Select(gap => renamed.Aggregate(gap, (text, pair) => RenameToken(text, pair)))];

        var faults = new List<string>();
        foreach (string gap in entry.SettleGaps)
            if (gaps.Remove(gap)) gaps.RemoveAll(g => g == gap);
            else if (!again) faults.Add($"{entry.Id}: settleGaps names a gap the finding does not hold: \"{gap}\".");

        gaps.RemoveAll(gap => Tokens(gap).Any(settled.Contains));
        if (treeGaps is not null)
        {
            gaps.RemoveAll(TreeGaps.IsRecomputed);
            gaps.AddRange(treeGaps);
        }
        gaps.AddRange(entry.OpenGaps);
        gaps = [.. gaps.Distinct(StringComparer.Ordinal)];

        if (gaps.Count > 0) FindingFileKeys.Set(file, "draftGaps", new JsonArray([.. gaps.Select(g => JsonValue.Create(g))]));
        else file.Remove("draftGaps");
        return faults;
    }

    static string RenameToken(string gap, XrefPair pair) => Xref().Replace(gap, m => m.Value == pair.From ? pair.To : m.Value);

    static IEnumerable<string> Tokens(string gap) => Xref().Matches(gap).Select(m => m.Value);

    [GeneratedRegex(@"@[^@\s]+@")]
    private static partial Regex Xref();
}
