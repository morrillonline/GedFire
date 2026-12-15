using GedCore;

namespace GedFire.Gen;

/// <summary>An event's date and place as Register prose writes them: spelled out in running text, abbreviated in a list.</summary>
internal static class EventProse
{
    /// <summary>"in Place, date" for an event, in the form a list of facts writes it.</summary>
    public static string EventString(GedEvent? e) => EventString(e, ProseForm.List);

    /// <summary>"in Place, date" for an event, in running text or in a list.</summary>
    public static string EventString(GedEvent? e, ProseForm form) => e is null ? "" : RegisterProse.Event(e.Date, e.Place, form);

    /// <summary>A GEDCOM date as Chicago writes it: "04 MAY 1915" reads "4 May 1915", "ABT 1850" reads "about 1850".</summary>
    public static string ProseDate(string date) => RegisterProse.Date(date, ProseForm.Text);

    /// <inheritdoc cref="RegisterProse.Date"/>
    public static string ProseDate(string date, ProseForm form) => RegisterProse.Date(date, form);

    /// <inheritdoc cref="RegisterProse.Place"/>
    public static string Place(string place, ProseForm form) => RegisterProse.Place(place, form);

    public static string PlaceAbbr(string place) => RegisterProse.PlaceAbbr(place);
}
