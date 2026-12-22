using GedCore;

namespace GedFire.Gen;

/// <summary>Which of a person's or family's facts a card shows, and in what order.</summary>
internal static class FactSequence
{
    // Facts that follow the death in a card, after the Died and Buried rows.
    static readonly HashSet<string> AfterDeathTags = new(StringComparer.Ordinal) { "BURI", "CREM" };

    public static IEnumerable<GedEvent> Life(GedIndividual person) =>
        person.Census
            .Concat(person.OtherEvents.Where(e => !AfterDeathTags.Contains(e.Tag)))
            .Concat(person.Attributes);

    // The title printed with the name.
    public static bool IsToldByName(GedIndividual person, GedEvent fact) => fact.Tag == "TITL" && fact.Value == person.Title;

    public static IEnumerable<GedEvent> AfterDeath(GedIndividual person) =>
        person.OtherEvents.Where(e => AfterDeathTags.Contains(e.Tag) && e != person.Burial);

    // The couple's facts: marriage, divorce and the rest, in date order.
    public static IEnumerable<GedEvent> Family(GedFamily fam) =>
        Chronological(new[] { fam.Marriage, fam.Divorce }.OfType<GedEvent>().Concat(fam.OtherEvents));

    // Dated facts by date; undated ones after them in document order.
    public static IEnumerable<GedEvent> Chronological(IEnumerable<GedEvent> facts) =>
        facts.OrderBy(f => GedDate.Parse(f.Date)
                           ?? (GedDate.ParseYear(f.Date) is > 0 and < 10000 and var year ? new DateTime(year, 1, 1) : DateTime.MaxValue));
}
