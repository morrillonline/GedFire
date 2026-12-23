namespace GedCore;

/// <summary>
/// The date operations of GEDCOM 7: parsing (all date parsing and arithmetic live in GedCore, so changeset
/// validation, HTML generation, matching and the CLI share one grammar), exact-date identity, and date-calc
/// arithmetic. Parsing never replaces the source date: <see cref="GedDateValue"/> is a derived interpretation
/// used for matching, ordering and calculation, never the stored DATE payload. The work is done by
/// <see cref="DateValueParser"/>, <see cref="ExactDateParser"/> and <see cref="DateArithmetic"/>.
/// </summary>
public static class GedDate
{
    /// <summary>The leading date qualifier (ABT, BEF, BET, …) normalized, or null for an exact date.</summary>
    public static string? Qualifier(string? dateStr) => DateValueParser.Qualifier(dateStr);

    /// <summary>
    /// The year of a raw GEDCOM date string: <see cref="ParseValue"/>'s FromYear, which accepts 1-4 digit years
    /// and keeps the left-of-slash convention for a dual date ("1745/46" -> 1745), or 0 when there is none.
    /// </summary>
    public static int ParseYear(string? dateStr) => ParseValue(dateStr)?.FromYear ?? 0;

    /// <summary>The primary/from date of whatever DateValue production matched (mirrors VB ParseDate).</summary>
    public static DateTime? Parse(string? dateStr) => ParseValue(dateStr)?.From;

    /// <summary>Where a date falls among others: its first day, else the start of its year; undated sorts last.</summary>
    public static DateTime SortKey(string? dateStr) =>
        Parse(dateStr) ?? (ParseYear(dateStr) is > 0 and < 10000 and var year ? new DateTime(year, 1, 1) : DateTime.MaxValue);

    /// <summary>Parse a raw GEDCOM DateValue per the 7.0.18 grammar; null for anything unparseable. Never throws.</summary>
    public static GedDateValue? ParseValue(string? dateStr) => DateValueParser.Parse(dateStr);

    /// <summary>
    /// The canonical identity of an exact, fully specified day-month-year date, used by the apply-time
    /// same-partner-same-date marriage conflict check: calendar, day, month, and resolved year.
    /// </summary>
    public readonly record struct ExactDateIdentity(string Calendar, int Day, int Month, int Year);

    /// <summary>The <see cref="ExactDateIdentity"/> of an exact date, or null for a partial, qualified, ranged or unparseable one.</summary>
    public static ExactDateIdentity? ExactFullDateIdentity(string? dateStr) => ExactDateParser.Identity(dateStr);

    /// <summary>Resolve the right-hand (New Style) year of a dual-dated year string ("1691/2" -> 1692).</summary>
    public static int ResolveDualYear(string year) => DualYear.Resolve(year);

    /// <summary>
    /// <c>--op normalize</c>: resolve one exact dual-dated Gregorian date's right-hand year and print it back with
    /// the same day and month. A plain year passes through unchanged. Throws <see cref="FormatException"/> for
    /// anything outside the exact day-month-year grammar.
    /// </summary>
    public static string NormalizeDualDate(string input)
    {
        if (!ExactDateParser.TryParse(input, allowDualYear: true, out int day, out int month, out int year, out string? error))
            throw new FormatException(error);
        return $"{day} {GedMonths.Abbreviation(month)} {year}";
    }

    /// <summary>
    /// Format a <see cref="DateTime"/> as "D MON YYYY", the shape <see cref="NormalizeDualDate"/> prints and
    /// <see cref="ParseExactGregorianDate"/> accepts, so a result can be pasted back into a later date-calc call.
    /// </summary>
    public static string FormatExactGregorianDate(DateTime date) =>
        $"{date.Day} {GedMonths.Abbreviation(date.Month)} {date.Year}";

    /// <summary>
    /// <c>--op add</c>/<c>sub</c>/<c>diff</c>: parse one exact Gregorian day-month-year date (no dual-dated year).
    /// Throws <see cref="FormatException"/> for anything outside that grammar, including a day/month/year
    /// combination the Gregorian calendar has no date for (e.g. 30 FEB).
    /// </summary>
    public static DateTime ParseExactGregorianDate(string input)
    {
        if (!ExactDateParser.TryParse(input, allowDualYear: false, out int day, out int month, out int year, out string? error))
            throw new FormatException(error);
        try
        {
            return new DateTime(year, month, day);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new FormatException($"'{input}' is not a valid calendar date.");
        }
    }

    /// <summary>date + age; see <see cref="DateArithmetic.Add"/>.</summary>
    public static DateTime AddAge(DateTime date, GedAge age) => DateArithmetic.Add(date, age);

    /// <summary>date - age; see <see cref="DateArithmetic.Subtract"/>.</summary>
    public static DateTime SubtractAge(DateTime date, GedAge age) => DateArithmetic.Subtract(date, age);

    /// <summary>Elapsed years, months and days between two dates; see <see cref="DateArithmetic.Diff"/>.</summary>
    public static GedAge Diff(DateTime from, DateTime to) => DateArithmetic.Diff(from, to);
}
