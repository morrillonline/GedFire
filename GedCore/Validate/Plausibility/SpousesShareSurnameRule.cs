using GedCore.Apply;
using GedCore.Matching;

namespace GedCore.Validate.Plausibility;

/// <summary>
/// GEN405: spouses share a surname. Info, not a Warning: sometimes real (a cousin marriage), but usually the
/// husband's name entered for a wife whose maiden name is unknown. Placeholders never match.
/// </summary>
internal sealed class SpousesShareSurnameRule : IPlausibilityRule
{
    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var fam in context.Families)
        {
            string husbSurname = PrimarySurname(context, fam.FirstChild("HUSB")?.Value);
            string wifeSurname = PrimarySurname(context, fam.FirstChild("WIFE")?.Value);
            if (UnknownName.IsPlaceholder(husbSurname) || husbSurname != wifeSurname) continue;

            diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Info, "GEN405",
                $"{fam.Xref} husband and wife both have surname \"{husbSurname}\"; the wife's married name may " +
                "have been entered as her maiden name -- use Unknown when the maiden name is not known",
                fam.Xref, "FAM"));
        }
    }

    static string PrimarySurname(PlausibilityContext context, string? xref)
    {
        if (context.FindIndividual(xref) is not { } indi) return "";
        var surname = GedNamePayload.Split(indi.FirstChild("NAME")?.FullValue()).Surname;
        return PersonNameNormalizer.Normalize(surname);
    }
}
