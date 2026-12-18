using GedCore.Points;
using GedFire.Gen;

namespace GedFire.TargetSelection;

/// <summary>
/// Which cards a study deals. A card outside the scope is withheld, never forced, and its reason starts with
/// <see cref="ReasonPrefix"/>.
/// </summary>
public interface ICardScope
{
    /// <summary>Every reason a scope gives starts with this, so a caller can tell a scope withholding from the other rules.</summary>
    public const string ReasonPrefix = "out of study scope: ";

    /// <summary>
    /// Why the card is outside the scope, or null when it is inside. A New child card is judged on
    /// <paramref name="family"/>; with no family given only the person is judged.
    /// </summary>
    string? WithheldReason(GedIndividual person, CardType cardType, GedFamily? family = null);

    /// <summary>
    /// Why the points card is outside the scope on <paramref name="tree"/>, or null when it is inside, names no person the
    /// tree holds, or has a class that is not a card type. A New child card is judged on <paramref name="family"/>.
    /// </summary>
    string? WithheldReason(GedModel tree, PointsCard card, string? family)
    {
        if (CardTypeExtensions.Parse(card.Class) is not { } cardType) return null;
        if (!tree.Individuals.TryGetValue(card.Xref, out var person)) return null;
        return WithheldReason(person, cardType, family is null ? null : tree.Families.GetValueOrDefault(family));
    }
}
