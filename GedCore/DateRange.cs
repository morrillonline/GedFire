using GedCore.Drafting;

namespace GedCore;

/// <summary>How wide a GEDCOM date is, reading an end without a day or month as its whole month or year.</summary>
public static class DateRange
{
    /// <summary>How many years either side of its year an ABT, CAL or EST date may fall.</summary>
    public const int SoftDateYears = 2;

    /// <summary>True for a BET … AND … range whose earliest and latest days are at most <paramref name="months"/> months apart.</summary>
    public static bool SpansAtMost(string? date, int months) =>
        !string.IsNullOrWhiteSpace(date)
        && Specificity.BetweenDays(date) is var (earliest, latest)
        && latest <= earliest.AddMonths(months);

    /// <summary>The earliest day any reading of <paramref name="date"/> allows; null when unknown, unreadable, or unbounded below (BEF, TO).</summary>
    public static DateOnly? Earliest(string? date) =>
        string.IsNullOrWhiteSpace(date) ? null : Specificity.Bounds(date, SoftDateYears)?.Earliest;

    /// <summary>The latest day any reading of <paramref name="date"/> allows; null when unknown, unreadable, or unbounded above (AFT, FROM).</summary>
    public static DateOnly? Latest(string? date) =>
        string.IsNullOrWhiteSpace(date) ? null : Specificity.Bounds(date, SoftDateYears)?.Latest;

    /// <summary>The earliest year <paramref name="date"/> names, ignoring its qualifier; null when it has no lower end (BEF) or no year.</summary>
    public static int? EarliestYear(string? date) => GedDate.ParseValue(date) switch
    {
        null => null,
        { Kind: GedDateKind.Before } => null,
        { FromYear: not 0 and var from } => from,
        _ => null,
    };

    /// <summary>The latest year <paramref name="date"/> names, ignoring its qualifier; null when it has no upper end (AFT) or no year.</summary>
    public static int? LatestYear(string? date) => GedDate.ParseValue(date) switch
    {
        null => null,
        { Kind: GedDateKind.After } => null,
        { Kind: GedDateKind.Between or GedDateKind.Period, ToYear: not 0 and var to } => to,
        { Kind: GedDateKind.Between or GedDateKind.Period } => null,
        { FromYear: not 0 and var from } => from,
        _ => null,
    };
}
