namespace GedCore.Validate.Plausibility;

/// <summary>
/// GEN402: no SEX structure. A completeness nudge, since SEX is optional in GEDCOM 7; an explicit "U" or "X"
/// is specified and not flagged.
/// </summary>
internal sealed class MissingSexRule : IPlausibilityRule
{
    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var indi in context.Individuals)
        {
            if (indi.Xref is null) continue;
            if (indi.FirstChild("SEX") is null)
                diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN402",
                    $"{indi.Xref} has no SEX recorded", indi.Xref, "INDI"));
        }
    }
}
