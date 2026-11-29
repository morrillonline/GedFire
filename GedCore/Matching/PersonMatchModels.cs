namespace GedCore.Matching;

public enum PersonMatchType { Single, Candidates, None }

public enum SuggestionReason { CloseSpelling, PartialName }

public sealed record PersonMatchEvent(int? Year, string? NormalizedPlace);

public sealed record PersonMatchParents(
    string? NormalizedFatherName,
    string? NormalizedMotherName);

public sealed record PersonMatchMarriage(
    string? NormalizedSpouseName,
    int? Year,
    string? NormalizedPlace);

/// <summary>
/// One candidate's pre-normalized, comparable fields, keyed by an opaque caller-chosen <see cref="Id"/>
/// (a real xref for find_person, a real xref or a provisional placeholder token for apply-time duplicate
/// detection). <see cref="DisplayName"/> only breaks ties in ordering/suggestion selection; it plays no role in scoring.
/// </summary>
public sealed record PersonMatchCandidate(
    string Id,
    string DisplayName,
    string NormalizedSurname,
    string NormalizedGiven,
    bool? IsMale,
    PersonMatchEvent? Birth,
    PersonMatchEvent? Death,
    PersonMatchParents? Parents,
    IReadOnlyList<PersonMatchMarriage> Marriages);

/// <summary>One matched or candidate person's id, with the scores that placed it.</summary>
/// <param name="Wildcard">A name part (query or candidate) is Unknown, so that part carried no evidence.</param>
public sealed record PersonMatchScore(
    string Id, double FinalScore, double RawScore, double NameOnlyScore, bool Wildcard = false);

/// <summary>One near-miss offered when nothing cleared the recall gate.</summary>
public sealed record PersonMatchSuggestion(string Id, SuggestionReason Reason, double Score);

public sealed record PersonMatchOutcome
{
    public required PersonMatchType PersonMatchType { get; init; }

    // The capped, scored recall set, ordered best-first: exactly one entry for Single when the recall set has
    // only one member, but consistently the capped recall set -- including weaker alternatives -- when Single
    // has a decisive winner among more than one recalled candidate; the requested cap for Candidates; empty for None.
    public IReadOnlyList<PersonMatchScore> Matches { get; init; } = [];

    // The size of the complete recall set before capping.
    public int TotalMatches { get; init; }

    // True when Matches.Count < TotalMatches.
    public bool Truncated { get; init; }

    // Populated only for None, at most 3, ordered best-first.
    public IReadOnlyList<PersonMatchSuggestion> Suggestions { get; init; } = [];
}
