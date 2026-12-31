namespace GedCore.Validate.Plausibility;

/// <summary>The days an event's date admits: a missing end is unbounded, and both are missing when it cannot be read.</summary>
internal readonly record struct EventDays(DateOnly? Earliest, DateOnly? Latest)
{
    public static EventDays Of(GedRecord? gedEvent)
    {
        string? date = gedEvent?.ChildrenByTag("DATE").LastOrDefault()?.FullValue();
        return new(DateRange.Earliest(date), DateRange.Latest(date));
    }

    /// <summary>True when every reading of this date is before every reading of <paramref name="other"/>.</summary>
    public bool IsBefore(EventDays other) => Latest is { } latest && other.Earliest is { } earliest && latest < earliest;

    /// <summary>The one day the date names; null when it admits several.</summary>
    public DateOnly? Exact => Earliest == Latest ? Earliest : null;
}
