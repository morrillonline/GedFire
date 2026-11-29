using static GedCore.Matching.MatchWeights;

namespace GedCore.Matching;

/// <summary>
/// The person-matching algorithm's pure scoring and classification core, shared so GedCore.Apply's new-person
/// duplicate detector and GedFire.Match.PersonMatcher call one implementation. It operates on the neutral
/// <see cref="PersonMatchCandidate"/> shape, with no GedIndividual, GedRecord or MCP types; callers adapt their
/// own data in and out. Query splitting, the name-only recall gate (<see cref="NameOnlyScorer"/>), weighted
/// evidence with availability normalization (<see cref="HintScorer"/>), classification thresholds, ordering and
/// suggestions are all defined exactly once.
/// </summary>
public sealed class PersonMatchCore
{
    // Recall gate, classification, and suggestion thresholds.
    const double RecallThreshold = 70.0;
    const double SuggestionLow = 55.0;
    const double SuggestionHigh = 69.0;
    // Public because match_record applies the same single-verdict floors to its own composite score.
    public const double SingleMatchMinScore = 90.0;
    public const double SingleMatchMargin = 10.0;
    const int DefaultCandidateCap = 8;
    const int SuggestionCap = 3;

    readonly record struct CandidateScore(PersonMatchCandidate Candidate, NameOnlyScore NameOnly, HintedScore Hinted);

    /// <summary>
    /// Resolve <paramref name="query"/> against <paramref name="candidates"/>.
    /// <paramref name="maxResults"/> caps how many scored recall candidates
    /// come back in <see cref="PersonMatchOutcome.Matches"/> (default 8);
    /// pass null for no cap. The cap never changes recall admission,
    /// scoring, ordering, or single/candidates/none classification.
    /// <paramref name="forDuplicateDetection"/> (default false, so find_person
    /// is unaffected) tightens both admission and classification for callers
    /// deciding whether two records are the *same person*, rather than just
    /// locating someone by name: a candidate whose known sex disagrees with
    /// <paramref name="hints"/>'s <see cref="MatchHints.IsMale"/> is dropped
    /// outright, and a candidate with no comparable evidence at all beyond
    /// the name itself (no hint field found anything on the candidate to
    /// agree or disagree with) can never reach Single or even appear as a
    /// scored match -- surname/given-name similarity alone is not enough to
    /// call two records the same person.
    /// </summary>
    public PersonMatchOutcome Match(
        IReadOnlyList<PersonMatchCandidate> candidates, string query, MatchHints? hints,
        NicknameDirectory nicknames, int? maxResults = DefaultCandidateCap,
        bool forDuplicateDetection = false)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(nicknames);
        if (maxResults is < 1)
            throw new ArgumentOutOfRangeException(nameof(maxResults), maxResults, "maxResults must be at least 1, or null for no cap.");
        hints ??= MatchHints.None;

        if (forDuplicateDetection && hints.IsMale is bool queryIsMale)
            candidates = [.. candidates.Where(c => c.IsMale is not bool candidateIsMale || candidateIsMale == queryIsMale)];

        var (querySurname, queryGiven, oneToken) = SplitQuery(query);

        var nameScored = new List<(PersonMatchCandidate Candidate, NameOnlyScore Score)>(candidates.Count);
        foreach (var candidate in candidates)
            nameScored.Add((candidate, NameOnlyScorer.Score(candidate, querySurname, queryGiven, oneToken, nicknames)));

        var recall = nameScored.Where(x => x.Score.Value >= RecallThreshold && x.Score.FieldFloorsMet).ToList();

        if (recall.Count == 0)
            return NoMatchOutcome(nameScored);

        var scored = recall
            .Select(x => new CandidateScore(x.Candidate, x.Score, HintScorer.Apply(x.Score, x.Candidate, hints, nicknames,
                requireEventAgreement: !forDuplicateDetection && (UnknownName.IsPlaceholder(querySurname)
                    || UnknownName.IsPlaceholder(x.Candidate.NormalizedSurname)))))
            .ToList();

        if (forDuplicateDetection)
        {
            scored = RequireEvidenceBeyondName(scored);
            if (scored.Count == 0)
                return NoMatchOutcome(nameScored);
        }

        var ordered = Order(scored);
        int totalMatches = ordered.Count;

        var top = ordered[0];
        bool isSingle = top.Hinted.FinalScore >= SingleMatchMinScore &&
                        (ordered.Count == 1 ||
                         top.Hinted.FinalScore - ordered[1].Hinted.FinalScore >= SingleMatchMargin);

        var capped = maxResults.HasValue ? ordered.Take(maxResults.Value).ToList() : ordered;
        bool truncated = capped.Count < totalMatches;

        return new PersonMatchOutcome
        {
            PersonMatchType = isSingle ? PersonMatchType.Single : PersonMatchType.Candidates,
            Matches = [.. capped.Select(ToScore)],
            TotalMatches = totalMatches,
            Truncated = truncated,
        };
    }

    public static (string Surname, string Given, bool OneToken) SplitQuery(string? query)
    {
        string normalized = PersonNameNormalizer.Normalize(query);
        var tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return tokens.Length switch
        {
            0 => ("", "", true),
            1 => (tokens[0], tokens[0], true),
            _ => (tokens[^1], string.Join(' ', tokens[..^1]), false),
        };
    }

    // No comparable evidence beyond the name itself (birth, death, parents, spouse -- everything a hint could
    // have compared and found nothing on) is evidence against, not neutral: a candidate reduced to "shares a
    // surname" never counts as a probable identity match.
    static List<CandidateScore> RequireEvidenceBeyondName(List<CandidateScore> scored) =>
        // A name with an Unknown part is too common to identify anyone, so a pair involving one also needs a
        // parent or spouse name that agrees.
        scored
            .Where(s => s.Hinted.AvailableWeight > s.NameOnly.Weight)
            .Where(s => !s.NameOnly.Wildcard || s.Hinted.RelationalAgreement)
            .ToList();

    static List<CandidateScore> Order(List<CandidateScore> scored) =>
    [
        .. scored
            .OrderBy(s => s.NameOnly.Wildcard)
            .ThenByDescending(s => s.Hinted.FinalScore)
            .ThenByDescending(s => s.Hinted.Raw)
            .ThenByDescending(s => s.NameOnly.Value)
            .ThenBy(s => s.Candidate.DisplayName, StringComparer.Ordinal)
            .ThenBy(s => s.Candidate.Id, StringComparer.Ordinal),
    ];

    static PersonMatchScore ToScore(CandidateScore s) =>
        new(s.Candidate.Id, s.Hinted.FinalScore, s.Hinted.Raw, s.NameOnly.Value, s.NameOnly.Wildcard);

    static PersonMatchOutcome NoMatchOutcome(List<(PersonMatchCandidate Candidate, NameOnlyScore Score)> nameScored)
    {
        var suggestions = nameScored
            .Where(x => x.Score.Value >= SuggestionLow && x.Score.Value <= SuggestionHigh)
            .OrderByDescending(x => x.Score.Value)
            .ThenBy(x => x.Candidate.DisplayName, StringComparer.Ordinal)
            .ThenBy(x => x.Candidate.Id, StringComparer.Ordinal)
            .Take(SuggestionCap)
            .Select(x => new PersonMatchSuggestion(
                x.Candidate.Id,
                x.Score.DecisiveSimilarity >= CloseSpellingThreshold
                    ? SuggestionReason.CloseSpelling
                    : SuggestionReason.PartialName,
                x.Score.Value))
            .ToList();

        return new PersonMatchOutcome { PersonMatchType = PersonMatchType.None, Suggestions = suggestions };
    }
}
