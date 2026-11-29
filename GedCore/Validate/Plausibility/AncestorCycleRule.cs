namespace GedCore.Validate.Plausibility;

/// <summary>GEN302: a person who is their own ancestor. An Error: logically impossible, not a judgment call.</summary>
internal sealed class AncestorCycleRule : IPlausibilityRule
{
    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        // Shared by the whole run so an ancestor reached from many descendants (pedigree collapse, not a cycle)
        // is walked once.
        var confirmedAcyclic = new HashSet<string>(StringComparer.Ordinal);
        foreach (var indi in context.Individuals)
        {
            if (indi.Xref is null || confirmedAcyclic.Contains(indi.Xref)) continue;
            var path = new HashSet<string>(StringComparer.Ordinal);
            string? revisited = FindCycle(context, indi.Xref, path, confirmedAcyclic);
            if (revisited is not null)
                diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Error, "GEN302",
                    $"{indi.Xref} is its own ancestor: {revisited} reappears in its FAMC parent chain",
                    indi.Xref, "FAMC"));
        }
    }

    // Returns the xref revisited within the current path, or null when the whole ancestor subtree is acyclic.
    // A person reached by two non-overlapping branches (cousin marriage) is not flagged: path only holds the
    // current branch's ancestors and is backtracked on return.
    static string? FindCycle(
        PlausibilityContext context, string xref, HashSet<string> path, HashSet<string> confirmedAcyclic)
    {
        if (!path.Add(xref)) return xref;

        if (!confirmedAcyclic.Contains(xref) && context.FindIndividual(xref) is { } indi)
        {
            foreach (var famcLink in indi.ChildrenByTag("FAMC"))
            {
                if (context.FindFamily(famcLink.Value) is not { } fam) continue;

                foreach (var parentXref in new[] { fam.FirstChild("HUSB")?.Value, fam.FirstChild("WIFE")?.Value })
                {
                    if (parentXref is null || parentXref == GedRecord.VoidPointer) continue;
                    string? cycle = FindCycle(context, parentXref, path, confirmedAcyclic);
                    if (cycle is not null)
                    {
                        path.Remove(xref);
                        return cycle;
                    }
                }
            }
            confirmedAcyclic.Add(xref);
        }

        path.Remove(xref);
        return null;
    }
}
