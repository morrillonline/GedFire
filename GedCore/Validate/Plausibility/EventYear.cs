namespace GedCore.Validate.Plausibility;

internal static class EventYear
{
    /// <summary>The year of an event's last DATE, or null when the event or its year is missing.</summary>
    public static int? Of(GedRecord? gedEvent)
    {
        if (gedEvent is null) return null;
        int year = GedDate.ParseYear(gedEvent.ChildrenByTag("DATE").LastOrDefault()?.FullValue());
        return year != 0 ? year : null;
    }
}
