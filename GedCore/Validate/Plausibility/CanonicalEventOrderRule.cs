namespace GedCore.Validate.Plausibility;

/// <summary>
/// GEN101: a date that cannot follow the person's other events (BIRT, BAPT/CHR, MARR, DEAT, BURI/PROB), including a
/// MARR after either spouse's own DEAT. Dates that could overlap are not flagged.
/// </summary>
internal sealed class CanonicalEventOrderRule : IPlausibilityRule
{
    sealed record Event(string Label, GedRecord? Record)
    {
        public EventDays Days { get; } = EventDays.Of(Record);
    }

    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var indi in context.Individuals)
            if (indi.Xref is { } xref) CheckPersonalSequence(context, indi, xref, diagnostics);

        foreach (var fam in context.Families)
            CheckMarriageAfterSpouseDeath(context, fam, diagnostics);
    }

    static void CheckPersonalSequence(
        PlausibilityContext context, GedRecord indi, string xref, ICollection<GedDiagnostic> diagnostics)
    {
        var birth = new Event("BIRT", indi.FirstChild("BIRT"));
        var bapt = new Event("BAPT/CHR", indi.ChildrenByTag("BAPT").LastOrDefault() ?? indi.ChildrenByTag("CHR").LastOrDefault());
        var death = new Event("DEAT", indi.FirstChild("DEAT"));
        var buri = new Event("BURI/PROB", indi.ChildrenByTag("BURI").LastOrDefault() ?? indi.ChildrenByTag("PROB").LastOrDefault());
        var marriages = indi.ChildrenByTag("FAMS")
            .Select(link => new Event("MARR", context.FindFamily(link.Value)?.ChildrenByTag("MARR").LastOrDefault()));

        (Event Earlier, Event Later)[] pairs =
        [
            (birth, bapt), (birth, death), (bapt, death), (death, buri), (birth, buri),
            .. marriages.SelectMany(marr => new[] { (birth, marr), (marr, death) }),
        ];
        foreach (var (earlier, later) in pairs)
            if (later.Days.IsBefore(earlier.Days))
                diagnostics.Add(Commentary.Regrade(
                    Finding($"{later.Label} is dated before {earlier.Label} on {xref}", xref, later.Label),
                    earlier.Record, later.Record));
    }

    // Not visible from either spouse's own sequence alone.
    static void CheckMarriageAfterSpouseDeath(
        PlausibilityContext context, GedRecord fam, ICollection<GedDiagnostic> diagnostics)
    {
        var marriage = new Event("MARR", fam.ChildrenByTag("MARR").LastOrDefault());

        foreach (var roleTag in new[] { "HUSB", "WIFE" })
        {
            string? spouseXref = fam.FirstChild(roleTag)?.Value;
            var death = new Event("DEAT", context.FindIndividual(spouseXref)?.FirstChild("DEAT"));
            if (death.Days.IsBefore(marriage.Days))
                diagnostics.Add(Commentary.Regrade(
                    Finding($"MARR on {fam.Xref} is dated after {spouseXref}'s own DEAT", fam.Xref!, "MARR"),
                    marriage.Record, death.Record));
        }
    }

    // The message holds no date, so a change to an already impossible date is not a new finding.
    static GedDiagnostic Finding(string message, string xref, string tag) =>
        new(GedDiagnosticSeverity.Error, "GEN101", message, xref, tag);
}
