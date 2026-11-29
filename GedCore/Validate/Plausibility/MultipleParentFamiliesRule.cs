namespace GedCore.Validate.Plausibility;

/// <summary>GEN304: more than one FAMC. Often legitimate (adoption, step-parentage), so only a Warning worth a look.</summary>
internal sealed class MultipleParentFamiliesRule : IPlausibilityRule
{
    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var indi in context.Individuals)
        {
            if (indi.Xref is null) continue;
            var famcXrefs = indi.ChildrenByTag("FAMC")
                .Where(f => f.Value != GedRecord.VoidPointer)
                .Select(f => f.Value)
                .ToHashSet(StringComparer.Ordinal);
            if (famcXrefs.Count > 1)
                diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN304",
                    $"{indi.Xref} belongs to {famcXrefs.Count} parent families (FAMC): {string.Join(", ", famcXrefs.OrderBy(x => x, StringComparer.Ordinal))}",
                    indi.Xref, "FAMC"));
        }
    }
}
