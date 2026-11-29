namespace GedCore.Validate.Plausibility;

/// <summary>
/// GEN101: events out of canonical order (BIRT, BAPT/CHR, MARR, DEAT, BURI/PROB), plus a MARR
/// recorded after either spouse's own DEAT.
/// </summary>
internal sealed class CanonicalEventOrderRule : IPlausibilityRule
{
    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var indi in context.Individuals)
        {
            if (indi.Xref is null) continue;
            CheckPersonalSequence(context, indi, indi.Xref, diagnostics);
        }

        foreach (var fam in context.Families)
            CheckMarriageAfterSpouseDeath(context, fam, diagnostics);
    }

    static void CheckPersonalSequence(
        PlausibilityContext context, GedRecord indi, string xref, ICollection<GedDiagnostic> diagnostics)
    {
        int? birth = EventYear.Of(indi.FirstChild("BIRT"));
        int? bapt = EventYear.Of(indi.ChildrenByTag("BAPT").LastOrDefault())
                    ?? EventYear.Of(indi.ChildrenByTag("CHR").LastOrDefault());
        int? death = EventYear.Of(indi.FirstChild("DEAT"));
        int? buri = EventYear.Of(indi.ChildrenByTag("BURI").LastOrDefault())
                    ?? EventYear.Of(indi.ChildrenByTag("PROB").LastOrDefault());

        FlagIfOutOfOrder(diagnostics, xref, birth, "BIRT", bapt, "BAPT/CHR");
        FlagIfOutOfOrder(diagnostics, xref, birth, "BIRT", death, "DEAT");
        FlagIfOutOfOrder(diagnostics, xref, bapt, "BAPT/CHR", death, "DEAT");
        FlagIfOutOfOrder(diagnostics, xref, death, "DEAT", buri, "BURI/PROB");
        FlagIfOutOfOrder(diagnostics, xref, birth, "BIRT", buri, "BURI/PROB");

        foreach (var famsLink in indi.ChildrenByTag("FAMS"))
        {
            var fam = context.FindFamily(famsLink.Value);
            if (fam is null) continue;

            int? marr = EventYear.Of(fam.ChildrenByTag("MARR").LastOrDefault());
            FlagIfOutOfOrder(diagnostics, xref, birth, "BIRT", marr, "MARR");
            FlagIfOutOfOrder(diagnostics, xref, marr, "MARR", death, "DEAT");
        }
    }

    // Not visible from either spouse's own sequence alone.
    static void CheckMarriageAfterSpouseDeath(
        PlausibilityContext context, GedRecord fam, ICollection<GedDiagnostic> diagnostics)
    {
        int? marr = EventYear.Of(fam.ChildrenByTag("MARR").LastOrDefault());
        if (marr is null) return;

        foreach (var roleTag in new[] { "HUSB", "WIFE" })
        {
            string? spouseXref = fam.FirstChild(roleTag)?.Value;
            var spouse = context.FindIndividual(spouseXref);
            if (spouse is null) continue;

            if (EventYear.Of(spouse.FirstChild("DEAT")) is int spouseDeath && marr.Value > spouseDeath)
                diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN101",
                    $"MARR ({marr}) on {fam.Xref} recorded after {spouseXref}'s own DEAT ({spouseDeath})",
                    fam.Xref, "MARR"));
        }
    }

    static void FlagIfOutOfOrder(
        ICollection<GedDiagnostic> diagnostics, string xref,
        int? earlierYear, string earlierTag, int? laterYear, string laterTag)
    {
        if (earlierYear is int earlier && laterYear is int later && later < earlier)
            diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN101",
                $"{laterTag} ({later}) recorded before {earlierTag} ({earlier}) on {xref}", xref, laterTag));
    }
}
