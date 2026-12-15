using System.Text.Json.Serialization;
using GedCore.Drafting;
using GedCore.Points;

namespace GedFire.Mcp;

/// <summary>The hash of what determines a changeset in one finding it was drafted from: the finding's draft and argument.</summary>
public sealed record FindingHash(string Id, string Sha256)
{
    /// <summary>The finding's file, when it came from one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? File { get; init; }
}

/// <summary>
/// What validate_changeset and check_plausibility say of one drafted changeset, reduced to what its author acts on: whether
/// it validates, each error, each card it closes or leaves open, and each plausibility finding.
/// </summary>
public sealed record ChangesetCheckDigest(bool Valid, IReadOnlyList<string> Errors, IReadOnlyList<PlausibilityFinding> Plausibility)
{
    /// <summary>The cards priced against the changeset; present only when cards were given.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PointsPreview? PointsPreview { get; init; }
}

/// <summary>
/// One changeset draft_changeset drafted: where it was written and the hash of those bytes, what it rests on, how hard its
/// identification was, and what is left for the author. <see cref="Decisions"/> lists the open ones unless the full result
/// was asked for; <see cref="DecisionsSummary"/> counts them all by kind.
/// </summary>
public sealed record DraftedChangeset(int Number, string? Path, string? Sha256, bool Success, IReadOnlyList<string> Errors)
{
    /// <summary>The person the changeset is for; absent from a changeset that serves several.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Target { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    public IReadOnlyList<DraftItemDigest> Items { get; init; } = [];
    public string Difficulty { get; init; } = "low";
    public IReadOnlyList<string> Cards { get; init; } = [];
    public IReadOnlyList<FindingHash> Findings { get; init; } = [];
    public IReadOnlyList<DraftDecision> Decisions { get; init; } = [];
    public string DecisionsSummary { get; init; } = DraftChangesetDigest.Summarize([]);

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ChangesetCheckDigest? Check { get; init; }

    /// <summary>This changeset with only its open decisions listed.</summary>
    public DraftedChangeset Quiet() => this with { Decisions = [.. Decisions.Where(d => d.Kind == DraftDecisionKinds.Open)] };
}
