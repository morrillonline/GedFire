using GedCore;
using GedFire.Gen;

namespace GedFire.TargetSelection;

/// <summary>
/// What each card type is worth for one subject: its nominal points and its difficulty, whose band adds the bonus.
/// The one place select_targets' prices are written, so a dealt card and an earned card are priced alike.
/// </summary>
public static class CardPrices
{
    public const int NewParentPoints = 10;
    public const int NewSpousePoints = 5;
    public const int NewChildPoints = 5;
    public const int BiographyPoints = 3;

    /// <summary>An Enrich person card's points for each gap it lists.</summary>
    public const int EnrichPointsPerGap = 1;

    /// <summary>New parent and New spouse: the era and region of the subject's birth, harder when the birth is not exact.</summary>
    public static DifficultyScore NewRelative(GedIndividual person) =>
        DifficultyScore.Compute(EraWeight(person.Birth?.Date), ExactnessRules.GeographyWeight(person.Birth?.Place), BirthAnchor(person));

    /// <summary>New child: the era and region of the family's marriage when recorded, else of the subject's birth.</summary>
    public static DifficultyScore NewChild(GedIndividual person, GedFamily? family)
    {
        var marriage = family?.Marriage;
        int era = marriage is not null && GedDate.ParseYear(marriage.Date) > 0
            ? ExactnessRules.EraWeight(GedDate.ParseYear(marriage.Date))
            : EraWeight(person.Birth?.Date);
        string? place = marriage is { Place.Length: > 0 } ? marriage.Place : person.Birth?.Place;
        return DifficultyScore.Compute(era, ExactnessRules.GeographyWeight(place), BirthAnchor(person));
    }

    /// <summary>Enrich person: the era of the subject's birth, else of the first listed fact that has a date; no anchor adjustment.</summary>
    public static DifficultyScore Enrich(GedIndividual person, IEnumerable<EnrichmentEntry> listed) =>
        DifficultyScore.Compute(
            EraWeight(NullIfEmpty(person.Birth?.Date) ?? listed.Select(f => f.CurrentDate).FirstOrDefault(d => d is not null)),
            ExactnessRules.GeographyWeight(person.Birth?.Place), contextAdjustment: 0);

    /// <summary>Biography: the era of the subject's birth, else of their death or first dated marriage; no anchor adjustment.</summary>
    public static DifficultyScore Biography(GedIndividual person) =>
        DifficultyScore.Compute(
            EraWeight(new[] { person.Birth?.Date, person.Death?.Date }
                .Concat(person.FamSpouse.Select(f => f.Marriage?.Date))
                .FirstOrDefault(d => !string.IsNullOrEmpty(d))),
            ExactnessRules.GeographyWeight(person.Birth?.Place), contextAdjustment: 0);

    static int BirthAnchor(GedIndividual person) =>
        ExactnessRules.IsExactDate(person.Birth?.Date) && ExactnessRules.IsExactPlace(person.Birth?.Place) ? 0 : 1;

    static int EraWeight(string? date)
    {
        int year = GedDate.ParseYear(date);
        return ExactnessRules.EraWeight(year > 0 ? year : null);
    }

    static string? NullIfEmpty(string? s) => string.IsNullOrEmpty(s) ? null : s;
}
