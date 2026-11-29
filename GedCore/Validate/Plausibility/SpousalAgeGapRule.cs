namespace GedCore.Validate.Plausibility;

/// <summary>GEN104: spouses born more than 30 years apart (Gramps' own default).</summary>
internal sealed class SpousalAgeGapRule : IPlausibilityRule
{
    const int MaxPlausibleAgeGap = 30;

    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var fam in context.Families)
        {
            int? husbBirth = BirthYear(context, fam.FirstChild("HUSB")?.Value);
            int? wifeBirth = BirthYear(context, fam.FirstChild("WIFE")?.Value);
            if (husbBirth is not int husband || wifeBirth is not int wife) continue;

            int gap = Math.Abs(husband - wife);
            if (gap > MaxPlausibleAgeGap)
                diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN104",
                    $"{fam.Xref} spouses are {gap} years apart in age (born {husband} and {wife})", fam.Xref, "FAM"));
        }
    }

    static int? BirthYear(PlausibilityContext context, string? xref) =>
        context.FindIndividual(xref) is { } person ? EventYear.Of(person.FirstChild("BIRT")) : null;
}
