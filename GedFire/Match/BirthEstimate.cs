using GedFire.Gen;

namespace GedFire.Match;

/// <summary>
/// The birth years a tree person with no dated birth can have, from his family's dates: the years that every one of
/// them allows. A child's birth or his first marriage puts him 13 to 70 years older; his death at most 120 years
/// after it; a parent's birth 13 to 70 years before him; a spouse's within 40 years of him. An open end stays open.
/// </summary>
public static class BirthEstimate
{
    /// <summary>The estimate; null when he has a dated birth, no family date, or dates that share no year.</summary>
    public static YearRange? Of(GedIndividual person)
    {
        if (YearRange.Of(person.Birth?.Date) is not null) return null;
        var bounds = Bounds(person).ToList();
        if (bounds.Count == 0) return null;

        int? earliest = bounds.Max(b => b.Earliest), latest = bounds.Min(b => b.Latest);
        if (earliest > latest) return null;
        return earliest is null && latest is null ? null : new YearRange(earliest, latest);
    }

    static IEnumerable<YearRange> Bounds(GedIndividual person)
    {
        foreach (var child in TreeKin.Children(person))
            if (Range(child.Birth) is { } born) yield return Shift(born, -70, -13);
        if (FirstMarriage(person) is { } married) yield return Shift(married, -70, -13);
        if (Range(person.DeathOrBurial) is { } died) yield return Shift(died, -120, 0);
        foreach (var parent in TreeKin.Parents(person))
            if (Range(parent.Birth) is { } born) yield return Shift(born, 13, 70);
        foreach (var spouse in TreeKin.Spouses(person))
            if (Range(spouse.Birth) is { } born) yield return Shift(born, -40, 40);
    }

    static YearRange? FirstMarriage(GedIndividual person) =>
        person.FamSpouse.Select(f => Range(f.Marriage)).OfType<YearRange>()
            .OrderBy(r => r.Earliest ?? r.Latest)
            .FirstOrDefault();

    static YearRange? Range(GedEvent? ev) => YearRange.Of(ev?.Date);

    static YearRange Shift(YearRange range, int earliestBy, int latestBy) =>
        new(range.Earliest + earliestBy, range.Latest + latestBy);
}
