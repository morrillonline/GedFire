using GedFire.Gen;

namespace GedFire.TargetSelection;

/// <summary>
/// The cards a run's new links earn. Only a person new to the tree earns New child or New parent, one of them, once: New
/// child when added as a child, held by the husband when he is in scope, else the wife; else New parent when added as a
/// parent, held by one of the children. A family a person became a spouse in, with a spouse, earns one New spouse card.
/// </summary>
internal static class LinkEarnings
{
    /// <param name="preferred">The children whose New parent card the run closed, who hold the card before any sibling.</param>
    public static IEnumerable<Earning> Find(EarningTrees trees, IReadOnlySet<string> preferred) =>
        NewChildren(trees).Concat(trees.People.SelectMany(person => NewSpouses(trees, person).Concat(NewParent(trees, person, preferred))));

    static IEnumerable<Earning> NewParent(EarningTrees trees, GedIndividual parent, IReadOnlySet<string> preferred)
    {
        if (trees.Existed(parent.Xref) || trees.ChildFamiliesAfter(parent.Xref).Count > 0) yield break;
        var link = parent.FamSpouse.OrderBy(f => f.Xref, StringComparer.Ordinal)
            .SelectMany(f => f.Children.Select(child => (Family: f, Child: child)))
            .OrderBy(l => !preferred.Contains(l.Child.Xref)).ThenBy(l => !trees.Existed(l.Child.Xref)).ThenBy(l => l.Child.Xref, StringComparer.Ordinal)
            .FirstOrDefault(l => trees.InScope(l.Child, CardType.NewParent));
        if (link.Child is not { } subject) yield break;
        string role = link.Family.Husband?.Xref == parent.Xref ? "father" : "mother";
        yield return new Earning(CardType.NewParent, subject.Xref, $"{role} {parent.Xref} of {subject.Xref} in {link.Family.Xref}",
            CardPrices.NewParentPoints, CardPrices.NewRelative(trees.PricedAs(subject.Xref)))
        {
            Added = parent.Xref,
        };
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

    static IEnumerable<Earning> NewChildren(EarningTrees trees)
    {
        var added = trees.Families.SelectMany(f => f.Children.Select(child => (Family: f, Child: child)))
            .Where(l => !trees.Existed(l.Child.Xref)).DistinctBy(l => l.Child.Xref);
        foreach (var (family, child) in added)
        {
            if (Holder(trees, family) is not { } holder) continue;
            var difficulty = CardPrices.NewChild(trees.PricedAs(holder.Xref), trees.PricedFamily(holder.Xref, family.Xref));
            yield return new Earning(CardType.NewChild, holder.Xref, $"CHIL {child.Xref} in {family.Xref}", CardPrices.NewChildPoints, difficulty)
            {
                Family = family.Xref, Added = child.Xref,
            };
        }
    }

    static GedIndividual? Holder(EarningTrees trees, GedFamily family) =>
        new[] { family.Husband, family.Wife }.OfType<GedIndividual>().FirstOrDefault(p => trees.InScope(p, CardType.NewChild, family));
}
