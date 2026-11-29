namespace GedCore.Validate.Plausibility;

/// <summary>GEN305: more than 3 distinct spouses (Gramps' own default).</summary>
internal sealed class ManySpousesRule : IPlausibilityRule
{
    const int MaxPlausibleSpouseCount = 3;

    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var indi in context.Individuals)
        {
            if (indi.Xref is null) continue;
            var spouseXrefs = indi.ChildrenByTag("FAMS")
                .Select(famsLink => context.FindFamily(famsLink.Value))
                .OfType<GedRecord>()
                .Select(fam => SpouseOf(indi.Xref, fam))
                .OfType<string>()
                .Where(spouse => spouse != GedRecord.VoidPointer)
                .ToHashSet(StringComparer.Ordinal);

            if (spouseXrefs.Count > MaxPlausibleSpouseCount)
                diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN305",
                    $"{indi.Xref} has {spouseXrefs.Count} distinct spouses recorded, exceeds {MaxPlausibleSpouseCount}",
                    indi.Xref, "FAMS"));
        }
    }

    static string? SpouseOf(string xref, GedRecord fam)
    {
        string? husband = fam.FirstChild("HUSB")?.Value;
        string? wife = fam.FirstChild("WIFE")?.Value;
        return husband == xref ? wife : wife == xref ? husband : null;
    }
}
