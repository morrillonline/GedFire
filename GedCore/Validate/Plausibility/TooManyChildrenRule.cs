namespace GedCore.Validate.Plausibility;

/// <summary>
/// GEN303: more children than Gramps' thresholds (12 mother, 15 father), counted per person across every
/// family they are a spouse in. Requires SEX M or F: GEDCOM 7 decouples the HUSB/WIFE tags from sex.
/// </summary>
internal sealed class TooManyChildrenRule : IPlausibilityRule
{
    const int MaxChildrenForMother = 12;
    const int MaxChildrenForFather = 15;

    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var indi in context.Individuals)
        {
            if (indi.Xref is null) continue;
            string? sex = indi.FirstChild("SEX")?.Value;
            if (sex is not ("M" or "F")) continue;
            int threshold = sex == "F" ? MaxChildrenForMother : MaxChildrenForFather;

            var childXrefs = indi.ChildrenByTag("FAMS")
                .Select(famsLink => context.FindFamily(famsLink.Value))
                .OfType<GedRecord>()
                .SelectMany(fam => fam.ChildrenByTag("CHIL"))
                .Where(chil => chil.Value != GedRecord.VoidPointer)
                .Select(chil => chil.Value)
                .ToHashSet(StringComparer.Ordinal);

            if (childXrefs.Count > threshold)
                diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN303",
                    $"{indi.Xref} has {childXrefs.Count} children recorded across linked families, exceeds {threshold}",
                    indi.Xref, "FAMS"));
        }
    }
}
