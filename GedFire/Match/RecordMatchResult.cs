using System.Text.Json.Serialization;

namespace GedFire.Match;

// ---------------------------------------------------------------------------
// match_record's result shape, one entry per record person. Pure data,
// serialized as-is; RecordMatcher builds it.
// ---------------------------------------------------------------------------

public sealed record RecordMatchResult(IReadOnlyList<RecordPersonMatch> Persons);

public sealed record RecordPersonMatch
{
    public required int Index { get; init; }
    public string? Role { get; init; }
    public required string Name { get; init; }

    /// <summary>"single", "weak", "candidates", or "none": find_person's confidence floors, with a single needing support beyond the name.</summary>
    public required string Verdict { get; init; }

    /// <summary>True when the record bound this person to a tree person by xref, which then is the confident match.</summary>
    public bool Bound { get; init; }

    /// <summary>The bound record person whose one matching tree relative this person is, when that identified them.</summary>
    public string? AnchoredBy { get; init; }

    public string? ConfidentMatchXref { get; init; }
    public double? ConfidentMatchScore { get; init; }

    /// <summary>The tree person this record person is bound or confidently matched to; null when none.</summary>
    [JsonIgnore] public string? ChosenXref => Verdict == RecordVerdict.Single ? ConfidentMatchXref : null;

    /// <summary>The second-ranked candidate, kept even when the candidate cap drops it.</summary>
    public string? RunnerUpXref { get; init; }
    public double? RunnerUpScore { get; init; }

    /// <summary>Viable candidates, best first, each with its composite score and subscores.</summary>
    public required IReadOnlyList<RecordCandidateMatch> Candidates { get; init; }

    /// <summary>Viable candidates left out of <see cref="Candidates"/> by the cap.</summary>
    public int CandidatesOmitted { get; init; }

    /// <summary>Every same-name person considered — nobody is silently dropped. Each non-leader carries its reason.</summary>
    public required IReadOnlyList<RecordSurveyEntry> SameNameSurvey { get; init; }

    /// <summary>True when no tree person remains viable: the record person may need to be created.</summary>
    public required bool PotentialNewPerson { get; init; }

    /// <summary>Near-miss names a potential new person might duplicate; empty otherwise.</summary>
    public required IReadOnlyList<RecordPossibleDuplicate> PossibleDuplicates { get; init; }
}

public sealed record RecordCandidateMatch
{
    public required string Xref { get; init; }
    public required string Name { get; init; }
    public string? Born { get; init; }
    public string? Died { get; init; }

    /// <summary>"birth-death" in years for the compact view; null when neither is known.</summary>
    [JsonIgnore] public string? Lifespan { get; init; }

    public required double Score { get; init; }
    public required RecordSubscores Subscores { get; init; }

    /// <summary>Each stated kin found in this candidate's own family records.</summary>
    public required IReadOnlyList<RecordKinMatch> MatchedKin { get; init; }

    /// <summary>Each fact of this candidate's tree record that conflicts with what the record states.</summary>
    public IReadOnlyList<RecordContradiction> Contradictions { get; init; } = [];

    /// <summary>What the record states that ties this candidate to people already identified.</summary>
    public IReadOnlyList<RecordAnchor> Anchors { get; init; } = [];

    /// <summary>"same" when the candidate bears the record person's first given name, else "near".</summary>
    public required string GivenName { get; init; }
}

/// <summary>Each 0–100; null when the record supplies no evidence for that dimension.</summary>
public sealed record RecordSubscores
{
    public required double Name { get; init; }
    public double? Lifespan { get; init; }
    public double? KinOverlap { get; init; }
    public double? Place { get; init; }
}

public sealed record RecordKinMatch(string Relation, string RecordName, string TreeXref, string TreeName)
{
    /// <summary>The index in the record's persons of the stated kin this entry matched; null when not known.</summary>
    [JsonIgnore] public int? RecordIndex { get; init; }
}

public sealed record RecordSurveyEntry
{
    public required string Xref { get; init; }
    public required string Name { get; init; }
    public string? Born { get; init; }
    public string? Died { get; init; }

    /// <summary>"leading", "candidate", or "excluded".</summary>
    public required string Outcome { get; init; }

    /// <summary>Why this person is not the match; null for the leader unless it is not a known person's relative of the stated kind.</summary>
    public string? Reason { get; init; }

    /// <summary>Each fact of this person's tree record that conflicts with what the record states.</summary>
    public IReadOnlyList<RecordContradiction> Contradictions { get; init; } = [];

    /// <summary>"same" when this person bears the record person's first given name, else "near".</summary>
    public required string GivenName { get; init; }

    /// <summary>This person's relationship to the record person's chosen match, e.g. "child"; null when none.</summary>
    public string? KinOfMatch { get; init; }

    /// <summary>The years between the event and this person's death or birth that a deathYear or eventYear entry reports.</summary>
    public int? YearsFromEvent { get; init; }

    /// <summary>"birth-death" in years, "?" for an unknown end; null when neither is known.</summary>
    public string? Lifespan { get; init; }
}

public sealed record RecordPossibleDuplicate(string Xref, string Name, string Reason, double Score);
