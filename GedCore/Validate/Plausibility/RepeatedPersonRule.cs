namespace GedCore.Validate.Plausibility;

/// <summary>GEN309: two people of near-same name, born within a year of each other, who share a parent or a spouse.</summary>
internal sealed class RepeatedPersonRule : IPlausibilityRule
{
    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        var reported = new HashSet<(string, string)>();
        foreach (var group in SharedRelatives(context))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            var people = group.Select(context.FindIndividual).OfType<GedRecord>().Distinct()
                .OrderBy(p => p.Xref, StringComparer.Ordinal).ToList();
            for (int i = 0; i < people.Count; i++)
                foreach (var other in people.Skip(i + 1).Where(o => LooksLike(people[i], o) && reported.Add((people[i].Xref!, o.Xref!))))
                    diagnostics.Add(Commentary.Regrade(
                        new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN309",
                            $"{people[i].Xref} and {other.Xref} look like one person entered twice", other.Xref, "INDI")
                        {
                            Identity = people[i].Xref,
                        },
                        people[i], people[i].FirstChild("BIRT"), other, other.FirstChild("BIRT")));
        }
    }

    // The children of each parent, and the partners of each spouse.
    static IEnumerable<IEnumerable<string>> SharedRelatives(PlausibilityContext context)
    {
        var families = context.Families
            .Select(f => (
                Partners: f.Children.Where(c => c.Tag is "HUSB" or "WIFE").Select(c => c.Value).ToList(),
                Children: f.ChildrenByTag("CHIL").Select(c => c.Value).ToList()))
            .ToList();
        var partnered = families.SelectMany(f => f.Partners.Select(p => (Person: p, Family: f)))
            .Where(p => context.FindIndividual(p.Person) is not null)
            .GroupBy(p => p.Person, p => p.Family, StringComparer.Ordinal);

        foreach (var person in partnered)
        {
            yield return person.SelectMany(f => f.Children);
            yield return person.SelectMany(f => f.Partners.Where(p => p != person.Key));
        }
    }

    static bool LooksLike(GedRecord person, GedRecord other) =>
        PersonNameLikeness.NearSame(person, other) && BornTogether(person, other);

    static bool BornTogether(GedRecord person, GedRecord other)
    {
        var first = EventDays.Of(person.FirstChild("BIRT"));
        var second = EventDays.Of(other.FirstChild("BIRT"));
        return first is { Earliest: { } from, Latest: { } to } && second is { Earliest: { } otherFrom, Latest: { } otherTo }
            && from <= otherTo.AddYears(1) && otherFrom <= to.AddYears(1);
    }
}
