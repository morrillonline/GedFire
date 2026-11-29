using GedCore.Apply;

namespace GedCore.Validate.Plausibility;

/// <summary>
/// GEN406: a given name of "Baby" or "Child". Info, not a Warning: right for a child who died unnamed,
/// wrong once a given name is known.
/// </summary>
internal sealed class PlaceholderGivenNameRule : IPlausibilityRule
{
    static readonly HashSet<string> PlaceholderGivenNames = new(StringComparer.OrdinalIgnoreCase) { "Baby", "Child" };

    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var indi in context.Individuals.Where(r => r.Xref is not null))
        {
            string given = GedNamePayload.Split(indi.FirstChild("NAME")?.FullValue()).GivenMiddle;
            if (!PlaceholderGivenNames.Contains(given)) continue;

            diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Info, "GEN406",
                $"{indi.Xref} has given name \"{given}\"; confirm the child died young without a name, " +
                "otherwise find the true given name",
                indi.Xref, "NAME"));
        }
    }
}
