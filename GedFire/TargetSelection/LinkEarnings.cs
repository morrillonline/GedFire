using GedFire.Gen;

namespace GedFire.TargetSelection;

/// <summary>
/// The cards a run's new links earn: a father or a mother a person had none of before, one New parent card each; a family
/// a person became a spouse in, with a spouse, one New spouse card; and each child linked to a family it was not a child
/// of before, one New child card, held by the husband when he is in scope, else the wife. A removed link earns nothing.
/// </summary>
internal static class LinkEarnings
{
    public static IEnumerable<Earning> Find(EarningTrees trees) =>
        trees.People.SelectMany(person => NewParents(trees, person).Concat(NewSpouses(trees, person)))
            .Concat(trees.Families.SelectMany(family => NewChildren(trees, family)));

    static IEnumerable<Earning> NewParents(EarningTrees trees, GedIndividual person)
    {
        if (!trees.InScope(person, CardType.NewParent)) yield break;
        var before = trees.ChildFamiliesBefore(person.Xref);
        var after = trees.ChildFamiliesAfter(person.Xref);
        foreach (var (role, parentOf) in new (string, Func<GedFamily, GedIndividual?>)[] { ("father", f => f.Husband), ("mother", f => f.Wife) })
        {
            if (before.Any(f => parentOf(f) is not null)) continue;
            if (after.FirstOrDefault(f => parentOf(f) is not null) is not { } family) continue;
            yield return new Earning(CardType.NewParent, person.Xref, $"{role} {parentOf(family)!.Xref} of {person.Xref} in {family.Xref}",
                CardPrices.NewParentPoints, CardPrices.NewRelative(trees.PricedAs(person.Xref)));
        }
    }

    static IEnumerable<Earning> NewSpouses(EarningTrees trees, GedIndividual person)
    {
        if (!trees.InScope(person, CardType.NewSpouse)) yield break;
        foreach (var family in person.FamSpouse)
        {
            if (family.SpouseOf(person) is not { } spouse) continue;
            var was = trees.Before.Families.GetValueOrDefault(family.Xref);
            if (was?.Husband?.Xref == person.Xref || was?.Wife?.Xref == person.Xref) continue;
            yield return new Earning(CardType.NewSpouse, person.Xref, $"spouse {spouse.Xref} in {family.Xref}",
                CardPrices.NewSpousePoints, CardPrices.NewRelative(trees.PricedAs(person.Xref)));
        }
    }

    static IEnumerable<Earning> NewChildren(EarningTrees trees, GedFamily family)
    {
        var held = trees.Before.Families.GetValueOrDefault(family.Xref)?.Children.Select(c => c.Xref).ToHashSet(StringComparer.Ordinal) ?? [];
        var added = family.Children.Where(c => !held.Contains(c.Xref)).ToList();
        if (added.Count == 0 || Holder(trees, family) is not { } holder) yield break;

        var difficulty = CardPrices.NewChild(trees.PricedAs(holder.Xref), trees.PricedFamily(holder.Xref, family.Xref));
        foreach (var child in added)
            yield return new Earning(CardType.NewChild, holder.Xref, $"CHIL {child.Xref} in {family.Xref}", CardPrices.NewChildPoints, difficulty)
            {
                Family = family.Xref,
            };
    }

    static GedIndividual? Holder(EarningTrees trees, GedFamily family) =>
        new[] { family.Husband, family.Wife }.OfType<GedIndividual>().FirstOrDefault(p => trees.InScope(p, CardType.NewChild, family));
}
