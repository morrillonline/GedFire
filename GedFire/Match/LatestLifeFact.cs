using GedFire.Gen;

namespace GedFire.Match;

/// <summary>A dated fact of a tree person, written as its tag and year range: "MARR 1728", "child BIRT 1829".</summary>
public sealed record DatedFact(string Text, YearRange Range);

/// <summary>
/// The fact that shows how long a tree person lived: his dated death (DEAT, else BURI); else whichever of his own
/// events, his marriages and his children's births begins latest, the earlier listed winning a tie.
/// </summary>
public static class LatestLifeFact
{
    // A burial, cremation or probate can follow a death by years, so none shows him alive.
    static readonly HashSet<string> AfterDeath = ["BURI", "CREM", "PROB"];

    public static DatedFact? Of(GedIndividual person)
    {
        if (person.DeathOrBurial is { } death && YearRange.Of(death.Date) is { } died)
            return new DatedFact($"{death.Tag} {died.Text}", died);
        return Facts(person)
            .Where(f => f.Range.Earliest is not null)
            .OrderByDescending(f => f.Range.Earliest)
            .FirstOrDefault();
    }

    static IEnumerable<DatedFact> Facts(GedIndividual person)
    {
        foreach (var ev in OwnEvents(person))
            if (Dated(ev.Tag, ev) is { } fact) yield return fact;
        foreach (var family in person.FamSpouse)
            if (Dated("MARR", family.Marriage) is { } fact) yield return fact;
        foreach (var child in TreeKin.Children(person))
            if (Dated("child BIRT", child.Birth) is { } fact) yield return fact;
    }

    // GEDCOM individual events only: RESI shares the census list but is an attribute.
    static IEnumerable<GedEvent> OwnEvents(GedIndividual person) =>
        new[] { person.Birth, person.Death, person.Will }.OfType<GedEvent>()
            .Concat(person.Census.Where(e => e.Tag == "CENS"))
            .Concat(person.OtherEvents.Where(e => !AfterDeath.Contains(e.Tag)));

    static DatedFact? Dated(string label, GedEvent? ev) =>
        YearRange.Of(ev?.Date) is { } range ? new DatedFact($"{label} {range.Text}", range) : null;
}
