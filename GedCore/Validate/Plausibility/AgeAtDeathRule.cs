namespace GedCore.Validate.Plausibility;

/// <summary>
/// GEN115: an age over 120 at death, or at burial when no death is recorded. A person with no death at all is
/// never flagged: an unresearched death is not a data problem. The oldest documented lifespan is about 122.
/// </summary>
internal sealed class AgeAtDeathRule : IPlausibilityRule
{
    const int MaxPlausibleAge = 120;

    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var indi in context.Individuals)
        {
            if (indi.Xref is null) continue;
            if (EventYear.Of(indi.FirstChild("BIRT")) is not int birth) continue;

            int? endYear = EventYear.Of(indi.FirstChild("DEAT"));
            string sourceTag = "DEAT";
            if (endYear is null)
            {
                endYear = EventYear.Of(indi.ChildrenByTag("BURI").LastOrDefault());
                sourceTag = "BURI";
            }
            if (endYear is not int end) continue;

            int age = end - birth;
            if (age > MaxPlausibleAge)
                diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN115",
                    $"{indi.Xref} would be {age} at {sourceTag} ({birth}-{end})", indi.Xref, sourceTag));
        }
    }
}
