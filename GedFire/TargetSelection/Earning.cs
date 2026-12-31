using GedCore.Points;

namespace GedFire.TargetSelection;

/// <summary>
/// One card a run earns, before it is priced: its type and subject, what earned it, and select_targets' price for it.
/// An Enrich person card is paid <see cref="Points"/> for each of its <see cref="Units"/> gaps closed, plus its bonus once;
/// any other card its points plus its bonus.
/// </summary>
internal sealed record Earning(CardType Type, string Xref, string Wrote, int Points, DifficultyScore Difficulty, int Units = 1)
{
    public string? Family { get; init; }

    /// <summary>For New child and New parent, the person new to the tree who earns the card.</summary>
    public string? Added { get; init; }

    public string Class => Type.ClassName();

    /// <summary>The card's points, or a drawn card's (<paramref name="drawn"/>) when one matches it, so the two always agree.</summary>
    public int Price(PointsCard? drawn) =>
        Type == CardType.EnrichPerson
            ? (drawn?.Points ?? Points) * Units + (drawn?.Bonus ?? Difficulty.Bonus)
            : drawn?.Points ?? Points + Difficulty.Bonus;

    /// <summary>
    /// Whether <paramref name="card"/> is this card as a draw dealt it: the same class and subject, and the same family where
    /// it gives one; an Enrich person card must be the one that names no single fact.
    /// </summary>
    public bool IsDrawnAs(PointsCard card) =>
        CardTypeExtensions.Parse(card.Class) == Type && card.Xref == Xref
        && (card.Family is null || card.Family == Family)
        && (Type != CardType.EnrichPerson || card.NamesNoSingleFact);
}
