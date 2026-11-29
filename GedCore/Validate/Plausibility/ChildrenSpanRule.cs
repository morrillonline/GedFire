namespace GedCore.Validate.Plausibility;

/// <summary>GEN105: more than 25 years between a family's first and last child (Gramps' own default).</summary>
internal sealed class ChildrenSpanRule : IPlausibilityRule
{
    const int MaxPlausibleSpan = 25;

    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var fam in context.Families)
        {
            var childYears = fam.ChildrenByTag("CHIL")
                .Select(c => context.FindIndividual(c.Value))
                .OfType<GedRecord>()
                .Select(child => EventYear.Of(child.FirstChild("BIRT")))
                .OfType<int>()
                .ToList();
            if (childYears.Count < 2) continue;

            int span = childYears.Max() - childYears.Min();
            if (span > MaxPlausibleSpan)
                diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN105",
                    $"{fam.Xref} children span {span} years, from {childYears.Min()} to {childYears.Max()}",
                    fam.Xref, "CHIL"));
        }
    }
}
