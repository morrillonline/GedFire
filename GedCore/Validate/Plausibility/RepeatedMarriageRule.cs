using GedCore.Matching;

namespace GedCore.Validate.Plausibility;

/// <summary>GEN308: two families of one husband and wife, or of near-same names married on one day.</summary>
internal sealed class RepeatedMarriageRule : IPlausibilityRule
{
    sealed record Marriage(GedRecord Family, GedRecord Husband, GedRecord Wife)
    {
        public GedRecord? Event { get; } = Family.ChildrenByTag("MARR").LastOrDefault();
    }

    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        var marriages = context.Families
            .Select(f => (Family: f, Husband: context.FindIndividual(f.FirstChild("HUSB")?.Value), Wife: context.FindIndividual(f.FirstChild("WIFE")?.Value)))
            .Where(f => f is { Family.Xref: not null, Husband: not null, Wife: not null })
            .Select(f => new Marriage(f.Family, f.Husband!, f.Wife!))
            .ToList();

        var samePeople = marriages.GroupBy(m => $"{m.Husband.Xref} {m.Wife.Xref}");
        var sameDay = marriages.GroupBy(m => EventDays.Of(m.Event).Exact?.ToString("O") ?? m.Family.Xref!);

        var reported = new HashSet<(string, string)>();
        foreach (var (first, second) in samePeople.SelectMany(Pairs).Concat(sameDay.SelectMany(Pairs).Where(p => NearSameNames(p.First, p.Second))))
            if (reported.Add((first.Family.Xref!, second.Family.Xref!)))
                diagnostics.Add(Commentary.Regrade(
                    new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN308",
                        $"{first.Family.Xref} and {second.Family.Xref} look like one marriage entered twice", second.Family.Xref, "FAM")
                    {
                        Identity = first.Family.Xref,
                    },
                    first.Family, first.Event, second.Family, second.Event));
    }

    static IEnumerable<(Marriage First, Marriage Second)> Pairs(IEnumerable<Marriage> group)
    {
        var list = group.ToList();
        return list.SelectMany((first, i) => list.Skip(i + 1).Select(second => (first, second)));
    }

    static bool NearSameNames(Marriage first, Marriage second) =>
        PersonNameLikeness.NearSame(first.Husband, second.Husband) && PersonNameLikeness.NearSame(first.Wife, second.Wife);
}
