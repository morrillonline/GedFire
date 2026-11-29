namespace GedCore.Validate.Plausibility;

/// <summary>
/// GEN111: a stated negative (NCHI 0, or a never-married fact) contradicted by linked families.
/// The never-married fact is read from the "_MSTAT" extension tag, a research convention rather than GEDCOM.
/// </summary>
internal sealed class ChildrenMarriageMismatchRule : IPlausibilityRule
{
    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var fam in context.Families)
            CheckFamily(fam, diagnostics);

        foreach (var indi in context.Individuals)
        {
            if (indi.Xref is null) continue;
            CheckChildlessClaim(context, indi, diagnostics);
            CheckNeverMarriedClaim(indi, diagnostics);
        }
    }

    static void CheckFamily(GedRecord fam, ICollection<GedDiagnostic> diagnostics)
    {
        if (fam.FirstChild("NCHI")?.Value != "0") return;
        if (HasChildLink(fam))
            diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN111",
                $"{fam.Xref} carries NCHI 0 but has one or more CHIL links", fam.Xref, "NCHI"));
    }

    static void CheckChildlessClaim(PlausibilityContext context, GedRecord indi, ICollection<GedDiagnostic> diagnostics)
    {
        if (indi.FirstChild("NCHI")?.Value != "0") return;

        bool hasChild = indi.ChildrenByTag("FAMS")
            .Select(f => context.FindFamily(f.Value))
            .Any(fam => fam is not null && HasChildLink(fam));
        if (hasChild)
            diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN111",
                $"{indi.Xref} carries NCHI 0 but has a child through a linked family", indi.Xref, "NCHI"));
    }

    static void CheckNeverMarriedClaim(GedRecord indi, ICollection<GedDiagnostic> diagnostics)
    {
        bool neverMarried = indi.ChildrenByTag("_MSTAT")
            .Any(m => m.FullValue().Contains("NO", StringComparison.OrdinalIgnoreCase)
                      || m.FullValue().Contains("NEVER MARRIED", StringComparison.OrdinalIgnoreCase));
        if (neverMarried && indi.ChildrenByTag("FAMS").Any(f => f.Value != GedRecord.VoidPointer))
            diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN111",
                $"{indi.Xref} carries a never-married fact but has a FAMS link", indi.Xref, "_MSTAT"));
    }

    static bool HasChildLink(GedRecord fam) =>
        fam.ChildrenByTag("CHIL").Any(c => c.Value != GedRecord.VoidPointer);
}
