namespace GedCore.Validate.Plausibility;

/// <summary>
/// GEN306: no FAMC and no FAMS. Legitimate for a standalone research candidate or a tree's root ancestor,
/// so only a Warning worth a look.
/// </summary>
internal sealed class DisconnectedIndividualRule : IPlausibilityRule
{
    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var indi in context.Individuals)
        {
            if (indi.Xref is null) continue;
            bool hasFamc = indi.ChildrenByTag("FAMC").Any(f => f.Value != GedRecord.VoidPointer);
            bool hasFams = indi.ChildrenByTag("FAMS").Any(f => f.Value != GedRecord.VoidPointer);
            if (!hasFamc && !hasFams)
                diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN306",
                    $"{indi.Xref} has no FAMC or FAMS link to any family", indi.Xref, "INDI"));
        }
    }
}
