namespace GedCore.Import;

/// <summary>What correlation decided for one source person.</summary>
public enum PersonOutcome { Matched, New, Ambiguous }

/// <summary>One master person a source person could be, with the score that ranked it.</summary>
public sealed record ImportCandidate(string Xref, string Name, double Score);

/// <summary>
/// The correlation decision for one source person: the master person it is (<see cref="PersonOutcome.Matched"/>), no
/// master person at all (<see cref="PersonOutcome.New"/>), or undecided, with why and the candidates.
/// </summary>
public sealed record PersonDecision(
    PersonOutcome Outcome, string? MasterXref = null, string? Reason = null, IReadOnlyList<ImportCandidate>? Candidates = null)
{
    public static readonly PersonDecision NewPerson = new(PersonOutcome.New);

    public static PersonDecision Matched(string masterXref) => new(PersonOutcome.Matched, masterXref);

    public static PersonDecision Ambiguous(string reason, IReadOnlyList<ImportCandidate> candidates) =>
        new(PersonOutcome.Ambiguous, Reason: reason, Candidates: candidates);
}
