using static GedCore.Matching.MatchWeights;

namespace GedCore.Matching;

internal readonly record struct NameOnlyScore(
    double Points, double Weight, double Value, double DecisiveSimilarity, bool FieldFloorsMet, bool Wildcard = false);

/// <summary>Scores a candidate's name alone against the query, which is the recall gate.</summary>
internal static class NameOnlyScorer
{
    // A part that is Unknown on either side is dropped: its points and its weight both leave the
    // score, and its floor no longer applies. With both parts dropped there is no name evidence.
    public static NameOnlyScore Score(
        PersonMatchCandidate candidate, string querySurname, string queryGiven, bool oneToken, NicknameDirectory nicknames)
    {
        bool surnameWild = UnknownName.IsPlaceholder(querySurname) || UnknownName.IsPlaceholder(candidate.NormalizedSurname);
        bool givenWild = UnknownName.IsPlaceholder(queryGiven) || UnknownName.IsPlaceholder(candidate.NormalizedGiven);
        if (surnameWild && givenWild)
            return new NameOnlyScore(0.0, 0.0, 0.0, 0.0, false, Wildcard: true);

        double surnameSim = JaroWinkler.Similarity(querySurname, candidate.NormalizedSurname);
        // Two different names that only look alike share no given-name evidence.
        double givenSim = nicknames.AreDistinct(FirstToken(queryGiven), FirstToken(candidate.NormalizedGiven), candidate.IsMale)
            ? 0.0
            : JaroWinkler.Similarity(queryGiven, candidate.NormalizedGiven);
        bool nicknameEquivalent = nicknames.AreEquivalent(FirstToken(queryGiven), FirstToken(candidate.NormalizedGiven), candidate.IsMale);
        double givenPoints = Math.Max(givenSim * GivenWeight, nicknameEquivalent ? GivenNicknameFixedPoints : 0.0);
        bool givenFloorMet = givenSim >= GivenNameAdmissionFloor || nicknameEquivalent;
        bool surnameFloorMet = surnameSim >= CloseSpellingThreshold;
        bool wildcard = surnameWild || givenWild;

        double points, weight, decisive;
        bool fieldFloorsMet;
        if (surnameWild)
        {
            (points, weight, decisive, fieldFloorsMet) = (givenPoints, GivenWeight, givenSim, givenFloorMet);
        }
        else if (givenWild)
        {
            (points, weight, decisive, fieldFloorsMet) = (surnameSim * SurnameWeight, SurnameWeight, surnameSim, surnameFloorMet);
        }
        else if (!oneToken)
        {
            points = surnameSim * SurnameWeight + givenPoints;
            weight = SurnameWeight + GivenWeight;
            decisive = surnameSim;
            // Only a two-token query lets one field's own strength admit a candidate on the weighted sum alone,
            // so gate that admission on both fields clearing their own floor (a documented nickname stands in
            // for the given-name floor).
            fieldFloorsMet = givenFloorMet && surnameFloorMet;
        }
        else
        {
            // One-token query: compare against both fields independently and let the better-scoring field
            // stand alone, with only that field's weight available. No second field rides along, so no floor applies.
            double surnameNormalized = surnameSim * 100.0;
            double givenNormalized = givenPoints / GivenWeight * 100.0;
            if (surnameNormalized >= givenNormalized)
            {
                points = surnameSim * SurnameWeight;
                weight = SurnameWeight;
                decisive = surnameSim;
            }
            else
            {
                points = givenPoints;
                weight = GivenWeight;
                decisive = givenSim;
            }
            fieldFloorsMet = true;
        }

        double value = weight > 0 ? points * 100.0 / weight : 0.0;
        return new NameOnlyScore(points, weight, value, decisive, fieldFloorsMet, wildcard);
    }

    public static string FirstToken(string normalized)
    {
        int space = normalized.IndexOf(' ');
        return space < 0 ? normalized : normalized[..space];
    }
}
