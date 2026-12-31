namespace GedCore.Validate.Plausibility;

/// <summary>GEN106: two births of one mother more than a day and less than eight months apart, however the dates are read.</summary>
internal sealed class CloseSiblingsRule : IPlausibilityRule
{
    const int MinimumMonths = 8;

    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        var byMother = BirthFamily.All(context)
            .Select(f => (Mother: f.Record.FirstChild("WIFE")?.Value, f.Children))
            .Where(f => context.FindIndividual(f.Mother) is not null)
            .GroupBy(f => f.Mother!, f => f.Children, StringComparer.Ordinal);

        foreach (var mother in byMother)
        {
            var births = mother.SelectMany(children => children).Distinct()
                .Select(c => (Child: c, Birth: c.FirstChild("BIRT")))
                .Select(c => (c.Child, c.Birth, Days: EventDays.Of(c.Birth)))
                .Where(c => c.Days is { Earliest: not null, Latest: not null })
                .OrderBy(c => c.Days.Earliest).ThenBy(c => c.Child.Xref, StringComparer.Ordinal)
                .ToList();

            for (int i = 0; i < births.Count; i++)
                foreach (var later in births.Skip(i + 1).Where(later => TooClose(births[i].Days, later.Days)))
                    diagnostics.Add(Commentary.Regrade(
                        new GedDiagnostic(GedDiagnosticSeverity.Error, "GEN106",
                            $"{births[i].Child.Xref} and {later.Child.Xref}, both born to {mother.Key}, are less than " +
                            $"{MinimumMonths} months apart", later.Child.Xref, "BIRT")
                        {
                            Identity = births[i].Child.Xref,
                        },
                        births[i].Birth, later.Birth));
        }
    }

    static bool TooClose(EventDays first, EventDays second) =>
        second.Earliest!.Value.DayNumber - first.Latest!.Value.DayNumber > 1
        && second.Latest!.Value < first.Earliest!.Value.AddMonths(MinimumMonths);
}
