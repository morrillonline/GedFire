using static GedCore.Matching.MatchWeights;

namespace GedCore.Matching;

internal readonly record struct HintedScore(double Raw, double AvailableWeight, double FinalScore, bool RelationalAgreement);

/// <summary>Adds the evidence a caller's hints (birth, death, parents, spouse, sex) give for or against a recalled candidate.</summary>
internal static class HintScorer
{
    public static HintedScore Apply(
        NameOnlyScore nameOnly, PersonMatchCandidate candidate, MatchHints hints, NicknameDirectory nicknames,
        bool requireEventAgreement)
    {
        double raw = nameOnly.Points;
        double available = nameOnly.Weight;

        bool eventAgreement = AddEventHint(hints.Birth, candidate.Birth, ref raw, ref available);
        eventAgreement |= AddEventHint(hints.Death, candidate.Death, ref raw, ref available);

        bool relational = false;
        if (hints.Parents is { } parentHints && candidate.Parents is { } parents)
        {
            relational |= AddNameHint(
                parentHints.Father, parents.NormalizedFatherName, ParentNameWeight, nicknames, isMale: true, ref raw, ref available);
            relational |= AddNameHint(
                parentHints.Mother, parents.NormalizedMotherName, ParentNameWeight, nicknames, isMale: false, ref raw, ref available);
        }

        relational |= AddSpouseHint(hints.Spouse, candidate.Marriages, nicknames, ref raw, ref available,
            out bool marriageAgreement);
        eventAgreement |= marriageAgreement;

        // Sex scores but stays out of AvailableWeight: duplicate detection needs evidence beyond
        // the name, and a bare sex agreement is not that.
        double scoredRaw = raw;
        double scoredAvailable = available;
        AddSexHint(hints.IsMale, candidate.IsMale, ref scoredRaw, ref scoredAvailable);

        double finalScore = scoredAvailable > 0 ? scoredRaw * 100.0 / scoredAvailable : 0.0;
        if (requireEventAgreement && !eventAgreement)
            finalScore = Math.Min(finalScore, PersonMatchCore.SingleMatchMinScore - 1.0);
        return new HintedScore(scoredRaw, available, finalScore, relational);
    }

    // Like every hint, it counts only when both sides have a value; a mismatch then scores below a candidate with no recorded sex.
    static void AddSexHint(bool? hint, bool? candidate, ref double raw, ref double available)
    {
        if (hint is not bool expected || candidate is not bool actual) return;

        available += SexWeight;
        if (expected == actual) raw += SexWeight;
    }

    static bool AddEventHint(
        EventHint? hint, PersonMatchEvent? candidate, ref double raw, ref double available)
    {
        if (hint is null || candidate is null) return false;

        double before = raw;
        AddYearHint(hint.Year, candidate.Year, EventYearWeight, ref raw, ref available);
        AddPlaceHint(hint.Place, candidate.NormalizedPlace, EventPlaceWeight, ref raw, ref available);
        return raw > before;
    }

    // True when the spouse name of the best-scoring marriage agrees.
    static bool AddSpouseHint(
        SpouseHint? hint, IReadOnlyList<PersonMatchMarriage> marriages, NicknameDirectory nicknames,
        ref double raw, ref double available, out bool eventAgreement)
    {
        eventAgreement = false;
        if (hint is null || marriages.Count == 0) return false;

        double bestRaw = 0.0;
        double bestAvailable = 0.0;
        double bestNormalized = 0.0;
        bool found = false;
        bool bestAgreed = false;

        foreach (var marriage in marriages)
        {
            double marriageRaw = 0.0;
            double marriageAvailable = 0.0;

            bool agreed = AddNameHint(
                hint.Name, marriage.NormalizedSpouseName, SpouseNameWeight, nicknames, isMale: null,
                ref marriageRaw, ref marriageAvailable);
            double namePoints = marriageRaw;
            AddYearHint(
                hint.Marriage?.Year, marriage.Year, MarriageYearWeight,
                ref marriageRaw, ref marriageAvailable);
            AddPlaceHint(
                hint.Marriage?.Place, marriage.NormalizedPlace, MarriagePlaceWeight,
                ref marriageRaw, ref marriageAvailable);

            double normalized = marriageAvailable > 0
                ? marriageRaw * 100.0 / marriageAvailable
                : 0.0;
            if (!found || normalized > bestNormalized ||
                (normalized == bestNormalized && marriageRaw > bestRaw))
            {
                found = true;
                bestRaw = marriageRaw;
                bestAvailable = marriageAvailable;
                bestNormalized = normalized;
                bestAgreed = agreed;
                eventAgreement = marriageRaw > namePoints;
            }
        }

        raw += bestRaw;
        available += bestAvailable;
        return bestAgreed;
    }

    static void AddYearHint(
        int? hintYear, int? candidateYear, double weight, ref double raw, ref double available)
    {
        if (hintYear is not int expected || candidateYear is not int actual) return;

        available += weight;
        int difference = Math.Abs(expected - actual);
        raw += difference switch
        {
            0 => weight,
            1 => weight * 2.0 / 3.0,
            2 => weight / 3.0,
            _ => 0.0,
        };
    }

    static void AddPlaceHint(
        string? hint, string? candidate, double weight, ref double raw, ref double available)
    {
        if (string.IsNullOrWhiteSpace(hint) || string.IsNullOrEmpty(candidate)) return;

        string normalizedHint = PlaceNormalizer.ForMatching(hint);
        if (normalizedHint.Length == 0) return;

        available += weight;
        if (candidate.Contains(normalizedHint, StringComparison.Ordinal) ||
            normalizedHint.Contains(candidate, StringComparison.Ordinal))
        {
            raw += weight;
        }
    }

    // True when the hint was comparable and agreed. The score credits any full-name similarity at the
    // threshold, but the return value also needs the given names to agree: relatives usually share a
    // surname, so Jabez Morrill and James Morrill are similar as whole names yet different people.
    static bool AddNameHint(
        string? hint, string? candidate, double weight, NicknameDirectory nicknames, bool? isMale,
        ref double raw, ref double available)
    {
        if (string.IsNullOrWhiteSpace(hint) || string.IsNullOrEmpty(candidate)) return false;

        string normalizedHint = PersonNameNormalizer.Normalize(hint);
        if (normalizedHint.Length == 0) return false;

        available += weight;
        string hintGiven = NameOnlyScorer.FirstToken(normalizedHint);
        string candidateGiven = NameOnlyScorer.FirstToken(candidate);
        if (JaroWinkler.Similarity(normalizedHint, candidate) < RelationalHintThreshold
            || nicknames.AreDistinct(hintGiven, candidateGiven, isMale)) return false;

        raw += weight;
        return GivenNamesAgree(hintGiven, candidateGiven, nicknames, isMale);
    }

    static bool GivenNamesAgree(string a, string b, NicknameDirectory nicknames, bool? isMale) =>
        a == b || JaroWinkler.Similarity(a, b) >= RelationalHintThreshold || nicknames.AreEquivalent(a, b, isMale);
}
