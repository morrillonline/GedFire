namespace GedCore;

/// <summary>
/// date-calc arithmetic: pure functions of the DateTime/GedAge values a caller supplies, with no document and
/// no GEDCOM string in or out. The DateTime is a local computational value; it never replaces the raw DATE payload.
/// </summary>
internal static class DateArithmetic
{
    /// <summary>
    /// date + age: years, then months, then days, each applied to the result of the step before it. Years and
    /// months clamp to the target month's last valid day; the final day step crosses month and year boundaries
    /// normally. Throws <see cref="ArgumentOutOfRangeException"/> if any step leaves the year 1-9999 range.
    /// </summary>
    public static DateTime Add(DateTime date, GedAge age) =>
        date.AddYears(age.Years).AddMonths(age.Months).AddDays(age.Days);

    /// <summary>date - age: the same year/month/day order as <see cref="Add"/>, each component negated.</summary>
    public static DateTime Subtract(DateTime date, GedAge age) =>
        date.AddYears(-age.Years).AddMonths(-age.Months).AddDays(-age.Days);

    /// <summary>
    /// Elapsed years/months/days between two dates via the same greedy calendar breakdown a gravestone's own
    /// inscribed age represents: the most whole years that fit, then the most whole months that fit in what's
    /// left, then the remaining days. Guarantees <c>Add(from, Diff(from, to)) == to</c>. Throws
    /// <see cref="ArgumentException"/> if <paramref name="from"/> is after <paramref name="to"/>.
    /// </summary>
    public static GedAge Diff(DateTime from, DateTime to)
    {
        if (from > to)
            throw new ArgumentException("'from' must not be after 'to'.", nameof(from));

        int years = to.Year - from.Year;
        var afterYears = from.AddYears(years);
        if (afterYears > to) { years--; afterYears = from.AddYears(years); }

        int months = 0;
        while (true)
        {
            var next = afterYears.AddMonths(months + 1);
            if (next > to) break;
            months++;
        }
        var afterMonths = afterYears.AddMonths(months);

        int days = (to - afterMonths).Days;
        return new GedAge(years, months, days);
    }
}
