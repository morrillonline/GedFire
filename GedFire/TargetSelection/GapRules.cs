namespace GedFire.TargetSelection;

/// <summary>The tunable thresholds of gap detection, and whether withheld cards are drawn anyway.</summary>
public sealed record GapRules
{
    public static readonly GapRules Default = new();

    public HonestRange HonestRange { get; init; } = HonestRange.Default;

    public NewChildLimits NewChild { get; init; } = NewChildLimits.Default;

    /// <summary>Draw every card a rule would withhold, so the owner can force one; only the cards <see cref="Scope"/> withholds are then reported as suppressed.</summary>
    public bool IncludeSuppressed { get; init; }

    /// <summary>The study's scope; null deals to everyone, as before the option existed. A card outside it is never dealt, even when forced.</summary>
    public ICardScope? Scope { get; init; }

    /// <summary>Also list on the Enrich person card each cited birth, death or marriage whose best QUAY is below this; null lists none for its grade alone.</summary>
    public int? BelowQuay { get; init; }
}
