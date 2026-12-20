using GedCore;
using GedCore.Apply;
using GedFire.Gen;

namespace GedFire.TargetSelection;

/// <summary>
/// The tree before and after a run, as the earning rules read it. A person the run creates is, before, a person with no
/// facts, notes or links. Scope is judged after; a price is read before, or after for a person the run creates.
/// </summary>
internal sealed class EarningTrees
{
    readonly ICardScope? _scope;
    readonly ILookup<string, GedFamily> _childOfBefore;
    readonly ILookup<string, GedFamily> _childOfAfter;

    public EarningTrees(ApplyResult run, ICardScope? scope)
    {
        BeforeDocument = run.Before!;
        AfterDocument = run.After!;
        Changes = run.Changes;
        Before = ModelBuilder.Build(BeforeDocument);
        After = ModelBuilder.Build(AfterDocument);
        _childOfBefore = ChildOf(Before);
        _childOfAfter = ChildOf(After);
        _scope = scope is PeopleScope people ? people.Including(CreatedLinkedTo(people)) : scope;
    }

    public GedDocument BeforeDocument { get; }
    public GedDocument AfterDocument { get; }
    public GedModel Before { get; }
    public GedModel After { get; }
    public TreeChanges Changes { get; }

    /// <summary>The people the run touched, or who belong to a family it touched, as they stand after it, in xref order.</summary>
    public IEnumerable<GedIndividual> People =>
        Families.SelectMany(f => new[] { f.Husband, f.Wife }.Concat(f.Children)).OfType<GedIndividual>()
            .Concat(Changes.Touched.Select(x => After.Individuals.GetValueOrDefault(x)).OfType<GedIndividual>())
            .DistinctBy(p => p.Xref).OrderBy(p => p.Xref, StringComparer.Ordinal);

    /// <summary>The families the run touched, as they stand after it, in xref order.</summary>
    public IEnumerable<GedFamily> Families =>
        Changes.Touched.Select(x => After.Families.GetValueOrDefault(x)).OfType<GedFamily>().OrderBy(f => f.Xref, StringComparer.Ordinal);

    public bool Existed(string xref) => Before.Individuals.ContainsKey(xref);

    /// <summary>The person before the run; a person the run creates had nothing.</summary>
    public GedIndividual Was(string xref) => Before.Individuals.GetValueOrDefault(xref) ?? new GedIndividual { Xref = xref };

    /// <summary>The person as their card is priced: before the run, or after it for a person the run creates.</summary>
    public GedIndividual PricedAs(string xref) => Before.Individuals.GetValueOrDefault(xref) ?? After.Individuals[xref];

    /// <summary>The family as a card of <paramref name="person"/> is priced, in the same tree as the person; null when that tree lacks it.</summary>
    public GedFamily? PricedFamily(string person, string family) =>
        (Existed(person) ? Before : After).Families.GetValueOrDefault(family);

    public IReadOnlyList<GedFamily> ChildFamiliesBefore(string xref) => [.. _childOfBefore[xref]];

    public IReadOnlyList<GedFamily> ChildFamiliesAfter(string xref) => [.. _childOfAfter[xref]];

    public bool InScope(GedIndividual person, CardType type, GedFamily? family = null) =>
        _scope?.WithheldReason(person, type, family) is null;

    static ILookup<string, GedFamily> ChildOf(GedModel tree) =>
        tree.Families.Values.SelectMany(f => f.Children.Select(c => (Child: c.Xref, Family: f))).ToLookup(p => p.Child, p => p.Family, StringComparer.Ordinal);

    // With a study that names its people, a person the run creates belongs to it when the run links them to one of them.
    IEnumerable<string> CreatedLinkedTo(PeopleScope people) =>
        After.Individuals.Values.Where(p => !Existed(p.Xref) && Relatives(p).Any(r => people.Lists(r.Xref))).Select(p => p.Xref);

    IEnumerable<GedIndividual> Relatives(GedIndividual person) =>
        _childOfAfter[person.Xref].SelectMany(f => new[] { f.Husband, f.Wife })
            .Concat(person.FamSpouse.SelectMany(f => f.Children.Append(f.SpouseOf(person))))
            .OfType<GedIndividual>();
}
