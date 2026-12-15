using System.Text.RegularExpressions;

namespace GedCore.Correlation;

/// <summary>
/// An extract is corrected only by adding text. Its parts are the runs of the record's words between ellipses (…), and a
/// corrected extract must hold each of them word for word, so a correction never drops evidence.
/// </summary>
public static partial class ExtractGrowth
{
    /// <summary>The parts of <paramref name="held"/> that <paramref name="corrected"/> no longer holds; empty when it only adds.</summary>
    public static IReadOnlyList<string> Lost(string held, string corrected) =>
        [.. Ellipsis().Split(held).Select(part => part.Trim()).Where(part => part.Length > 0 && !corrected.Contains(part, StringComparison.Ordinal))];

    [GeneratedRegex(@"\s*…\s*")]
    private static partial Regex Ellipsis();
}
