namespace GedCore.Validate.Plausibility;

/// <summary>GEN103: a spouse under 12 at the marriage event.</summary>
internal sealed class MarriageAgeRule : IPlausibilityRule
{
    const int MinMarriageAge = 12;

    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var fam in context.Families)
        {
            int? marr = EventYear.Of(fam.ChildrenByTag("MARR").LastOrDefault());
            if (marr is null) continue;

            foreach (var roleTag in new[] { "HUSB", "WIFE" })
            {
                string? spouseXref = fam.FirstChild(roleTag)?.Value;
                var spouse = context.FindIndividual(spouseXref);
                if (spouse is null || EventYear.Of(spouse.FirstChild("BIRT")) is not int spouseBirth) continue;

                int age = marr.Value - spouseBirth;
                if (age < MinMarriageAge)
                    diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN103",
                        $"{spouseXref} was {age} at MARR ({marr}) on {fam.Xref}", fam.Xref, "MARR"));
            }
        }
    }
}
