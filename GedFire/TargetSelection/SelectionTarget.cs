namespace GedFire.TargetSelection;

/// <summary>
/// One self-contained research target — enough detail that an agent can
/// immediately start work with no further context.
/// At most one of <see cref="KnownParent"/>, <see cref="SpouseFamily"/>,
/// <see cref="Enrichments"/> is populated, matching <see cref="CardType"/>;
/// a Biography target carries none of them.
/// </summary>
public sealed record SelectionTarget
{
    public required string Xref { get; init; }
    public required string Name { get; init; }
    public required string Surname { get; init; }
    public string? Born { get; init; }
    public string? Died { get; init; }

    public required string CardType { get; init; }
    public required int NominalPoints { get; init; }
    public required DifficultyEntry Difficulty { get; init; }

    /// <summary>NominalPoints + Difficulty's bonus: the total expected payoff shown to the researcher.</summary>
    public required int Score { get; init; }

    /// <summary>The best-scoring people the GEN301 duplicate test pairs with this one; empty when none.</summary>
    public IReadOnlyList<PossibleDuplicateEntry> PossibleDuplicateOf { get; init; } = [];

    /// <summary>How many people the duplicate test paired with this one, including any beyond the listed few.</summary>
    public int PossibleDuplicateCount { get; init; }

    /// <summary>New parent only: the one recorded parent, if any.</summary>
    public KnownParentEntry? KnownParent { get; init; }

    /// <summary>New child only: the spouse family that has no children recorded.</summary>
    public SpouseFamilyEntry? SpouseFamily { get; init; }

    /// <summary>Enrich person only: every birth, death and marriage whose date or place is not exact or that has no citation, and, when asked, whose best QUAY is below a grade; one entry per fact. The card's points are one per missing part across all of them.</summary>
    public IReadOnlyList<EnrichmentEntry>? Enrichments { get; init; }
}

public sealed record DifficultyEntry
{
    public required DifficultyBand Band { get; init; }
    public required int EraWeight { get; init; }
    public required int GeoWeight { get; init; }
    public required int ContextAdjustment { get; init; }
}

public sealed record PossibleDuplicateEntry(string Xref, double Score);

public sealed record KnownParentEntry
{
    public required string Xref { get; init; }
    public required string Name { get; init; }
}

public sealed record SpouseFamilyEntry
{
    public required string FamilyXref { get; init; }
    public string? SpouseXref { get; init; }
    public string? SpouseName { get; init; }
}

public sealed record EnrichmentEntry
{
    /// <summary>"Birth", "Marriage", "Death", or "Burial" (an exact burial standing for the death, listed only for its grade).</summary>
    public required string Fact { get; init; }
    public string? CurrentDate { get; init; }
    public string? CurrentPlace { get; init; }
    public required bool MissingDate { get; init; }
    public required bool MissingPlace { get; init; }

    /// <summary>The fact has no citation; a first citation closes this, whatever the date and place.</summary>
    public required bool MissingCitation { get; init; }

    /// <summary>Only when the deal asked for it: the QUAY the fact's best citation is below. A citation that raises the grade is a point.</summary>
    public int? BelowQuay { get; init; }

    /// <summary>With <see cref="BelowQuay"/>: the fact's best citation QUAY, null when no citation carries one.</summary>
    public int? CurrentQuay { get; init; }
}
