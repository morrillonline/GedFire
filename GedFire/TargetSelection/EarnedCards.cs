using GedCore.Apply;
using GedCore.Points;

namespace GedFire.TargetSelection;

/// <summary>
/// Every card a run earns by what it wrote to the tree, whether or not a draw dealt it: the cards its new links earn
/// (<see cref="LinkEarnings"/>) and those its writes on a person earn (<see cref="RecordEarnings"/>), each priced as
/// select_targets prices it with only the study's scope withholding. A drawn card that matches an earned card lends it
/// its price, and a drawn card the points preview closed that no earned card covers is listed as the preview paid it.
/// </summary>
public static class EarnedCards
{
    /// <summary>
    /// The cards a sequence of changesets earns, the same as one changeset doing its work, each listed with the first step
    /// after which it is earned.
    /// </summary>
    /// <param name="steps">The run so far after each changeset, in order; the last is the whole sequence.</param>
    public static IReadOnlyList<IReadOnlyList<EarnedCard>> ByStep(IReadOnlyList<ApplyResult> steps, ICardScope? scope)
    {
        if (steps.Count == 0) return [];
        var soFar = steps.Select(step => Find(step, scope).Select(c => c.Identity).ToHashSet(StringComparer.Ordinal)).ToList();
        var whole = Find(steps[^1], scope).ToLookup(card => soFar.FindIndex(found => found.Contains(card.Identity)));
        return [.. Enumerable.Range(0, steps.Count).Select(i => (IReadOnlyList<EarnedCard>)[.. whole[i]])];
    }

    /// <param name="run">The run, with the documents before and after it; a run that changed nothing earns nothing.</param>
    /// <param name="scope">The study's scope, judged after the run; null earns every card.</param>
    /// <param name="drawn">The cards a draw dealt, given with the run.</param>
    /// <param name="preview">The points preview of <paramref name="drawn"/> against the run.</param>
    public static IReadOnlyList<EarnedCard> Find(
        ApplyResult run, ICardScope? scope, IReadOnlyList<PointsCard>? drawn = null, PointsPreview? preview = null)
    {
        if (run.Before is null || run.After is null) return [];
        var trees = new EarningTrees(run, scope);
        drawn ??= [];

        var earnings = LinkEarnings.Find(trees, ClosedNewParentSubjects(drawn, preview)).Concat(RecordEarnings.Find(trees)).ToList();
        var cards = earnings.Select(e => Priced(e, drawn.FirstOrDefault(e.IsDrawnAs))).ToList();
        cards.AddRange(ClosedDrawnCards(trees, earnings, drawn, preview));
        return [.. cards
            .OrderBy(c => c.Xref, StringComparer.Ordinal)
            .ThenBy(c => CardTypeExtensions.Parse(c.Class))
            .ThenBy(c => c.Family, StringComparer.Ordinal)
            .ThenBy(c => c.Wrote, StringComparer.Ordinal)];
    }

    static HashSet<string> ClosedNewParentSubjects(IReadOnlyList<PointsCard> drawn, PointsPreview? preview)
    {
        var closed = (preview?.Closed ?? []).Select(c => c.CardKey).ToHashSet(StringComparer.Ordinal);
        return drawn.Where(c => closed.Contains(c.Key) && CardTypeExtensions.Parse(c.Class) == CardType.NewParent)
            .Select(c => c.Xref).ToHashSet(StringComparer.Ordinal);
    }

    // A card a draw dealt keeps the key and gap the draw gave it.
    static EarnedCard Priced(Earning earning, PointsCard? drawn) =>
        new(drawn?.Key ?? $"{earning.Xref}|{earning.Class}", earning.Class, earning.Xref, earning.Price(drawn), earning.Wrote)
        {
            Family = earning.Family, Gap = drawn?.Gap,
            Identity = earning.Added
                ?? (earning.Type == CardType.NewSpouse ? $"{earning.Xref}|{earning.Wrote}" : $"{earning.Xref}|{earning.Class}"),
        };

    // A drawn card closed in the preview that no earned card stands for, such as an enrich card naming one fact.
    static IEnumerable<EarnedCard> ClosedDrawnCards(
        EarningTrees trees, IReadOnlyList<Earning> earnings, IReadOnlyList<PointsCard> drawn, PointsPreview? preview)
    {
        foreach (var closed in preview?.Closed ?? [])
        {
            if (drawn.FirstOrDefault(c => c.Key == closed.CardKey && c.Family == closed.Family) is not { } card) continue;
            var type = CardTypeExtensions.Parse(card.Class);
            if (type is null || earnings.Any(e => e.IsDrawnAs(card) || Covers(e, card, type.Value))) continue;
            if (trees.After.Individuals.GetValueOrDefault(card.Xref) is not { } subject) continue;
            if (!trees.InScope(subject, type.Value, card.Family is null ? null : trees.After.Families.GetValueOrDefault(card.Family))) continue;
            yield return new EarnedCard(closed.CardKey, type.Value.ClassName(), card.Xref, closed.Points, closed.Wrote)
            {
                Family = card.Family, Gap = card.Gap,
            };
        }
    }

    // An earned card already pays for what the drawn card closed: the subject's card of its class, or the family's New child card.
    static bool Covers(Earning earning, PointsCard card, CardType type) =>
        earning.Type == type && (earning.Xref == card.Xref || type == CardType.NewChild && card.Family is not null && earning.Family == card.Family);
}
