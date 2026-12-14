using System.Text.RegularExpressions;

namespace GedCore.Correlation;

/// <summary>
/// Dates as findings and the tree write them, compared for correlation. A plain date reads as its day, month and year,
/// with ABT, CAL or EST marking it approximate; a range or a bound reads as nothing and is never judged.
/// </summary>
public static partial class FindingDates
{
    /// <summary>A plain date: <see cref="Day"/> and <see cref="Month"/> are null when the date does not give them.</summary>
    public sealed record Parts(int? Day, string? Month, int Year, bool Approximate);

    /// <summary>The date's parts, or null for a range, a bound or anything else.</summary>
    public static Parts? Read(string? text)
    {
        var match = PlainDate().Match(Normal(text));
        if (!match.Success) return null;
        return new Parts(
            match.Groups["day"].Success ? int.Parse(match.Groups["day"].Value) : null,
            match.Groups["month"].Success ? match.Groups["month"].Value : null,
            int.Parse(match.Groups["year"].Value),
            match.Groups["approx"].Success);
    }

    /// <summary>The date upper-cased with its spaces collapsed; the tree writes a one-digit day with a leading zero, a finding may not.</summary>
    public static string Normal(string? text) =>
        LeadingZero().Replace(Spaces().Replace((text ?? "").Trim(), " ").ToUpperInvariant(), "");

    public static bool Same(string? a, string? b) => Normal(a) == Normal(b);

    /// <summary>
    /// Two dates that cannot both be right: plain dates whose years, months or days differ. An approximate date conflicts
    /// only when its year is more than two years off; a range or a bound never conflicts.
    /// </summary>
    public static bool Conflict(string? a, string? b)
    {
        if (Read(a) is not { } x || Read(b) is not { } y) return false;
        if (x.Approximate || y.Approximate) return Math.Abs(x.Year - y.Year) > 2;
        if (x.Year != y.Year) return true;
        if (x.Month is not null && y.Month is not null && x.Month != y.Month) return true;
        return x.Day is not null && y.Day is not null && x.Month == y.Month && x.Day != y.Day;
    }

    /// <summary>The held date says everything the stated one does: the same date, or the stated one is a less exact form of it ("1799" or "MAR 1799" of "12 MAR 1799").</summary>
    public static bool Covers(string? held, string? stated)
    {
        if (Same(held, stated)) return true;
        if (Read(held) is not { } h || Read(stated) is not { } s) return false;
        return h.Year == s.Year && (s.Month is null || s.Month == h.Month) && (s.Day is null || s.Day == h.Day);
    }

    /// <summary>The held date is a more specific form of the stated one.</summary>
    public static bool MoreSpecific(string? held, string? stated) => !Same(held, stated) && Covers(held, stated);

    [GeneratedRegex(@"^(?:(?<approx>ABT|CAL|EST) )?(?:(?:(?<day>\d{1,2}) )?(?<month>JAN|FEB|MAR|APR|MAY|JUN|JUL|AUG|SEP|OCT|NOV|DEC) )?(?<year>\d{3,4})$")]
    private static partial Regex PlainDate();

    [GeneratedRegex(@"^0(?=\d )")]
    private static partial Regex LeadingZero();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
