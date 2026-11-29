namespace GedCore.Matching;

/// <summary>Evidence weights and similarity thresholds the match scorers share.</summary>
internal static class MatchWeights
{
    public const double SurnameWeight = 35.0;
    public const double GivenWeight = 25.0;
    public const double GivenNicknameFixedPoints = 24.0;
    public const double EventYearWeight = 15.0;
    public const double EventPlaceWeight = 15.0;
    public const double ParentNameWeight = 20.0;
    public const double SpouseNameWeight = 20.0;
    public const double MarriageYearWeight = 10.0;
    public const double MarriagePlaceWeight = 10.0;
    public const double SexWeight = 10.0;

    public const double CloseSpellingThreshold = 0.85;
    public const double RelationalHintThreshold = 0.85;

    // Floor on each name field itself for two-token queries, on top of the weighted-sum recall threshold.
    // Without it, one strong field alone clears the threshold regardless of how unrelated the other field is:
    // SurnameWeight (35) is already 58% of the 60-point two-token pool, so any givenSim >= 0.28 pushes the sum
    // over 70, and Jaro-Winkler routinely scores unrelated given names above that. Both floors are necessary
    // conditions, not an alternate score: they never admit a candidate the weighted sum would reject.
    //
    // The surname floor reuses CloseSpellingThreshold: below it, two surnames share only a coincidental few
    // letters ("Moore" vs "Morrill" is 0.74).
    //
    // The given-name floor is lower, because a genuine nickname that isn't in the directory must still be
    // recalled by raw similarity: "Bill" vs "William" is 0.73, a real shortening. It sits just under that, while
    // still excluding a coincidental overlap like "Eunice" vs "Ezekiel" (0.68).
    public const double GivenNameAdmissionFloor = 0.70;
}
