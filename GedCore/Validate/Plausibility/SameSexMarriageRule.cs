namespace GedCore.Validate.Plausibility;

/// <summary>GEN403: a marriage between two people of the same recorded sex. A prompt to review, not an error.</summary>
internal sealed class SameSexMarriageRule : IPlausibilityRule
{
    const int FirstNationalLegalizationYear = 2001;

    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var fam in context.Families)
        {
            var marriages = fam.ChildrenByTag("MARR").ToList();
            if (marriages.Count == 0) continue;
            if (context.FindIndividual(fam.FirstChild("HUSB")?.Value) is not { } first) continue;
            if (context.FindIndividual(fam.FirstChild("WIFE")?.Value) is not { } second) continue;
            string? sex = first.FirstChild("SEX")?.Value;
            if (sex is not ("M" or "F") || second.FirstChild("SEX")?.Value != sex) continue;

            diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN403",
                $"{fam.Xref} records a same-sex marriage: {first.Xref} and {second.Xref} both have SEX {sex}. {ContextFor(marriages)}",
                fam.Xref, "MARR"));
        }
    }

    static string ContextFor(IReadOnlyList<GedRecord> marriages)
    {
        var historicalMarriage = marriages.FirstOrDefault(marriage =>
            PredatesFirstNationalLegalization(GedDate.ParseValue(marriage.FirstChild("DATE")?.Value)));
        return historicalMarriage is null
            ? "Review supporting evidence and applicable local law; same-sex marriages are supported and are not inherently errors."
            : $"The recorded marriage date ({historicalMarriage.FirstChild("DATE")!.Value}) predates the first national legalization " +
              $"of same-sex civil marriage (Netherlands, {FirstNationalLegalizationYear}); " +
              "review the historical context, local law, date, identities, and relationship in the sources. " +
              "This is not inherently an error.";
    }

    static bool PredatesFirstNationalLegalization(GedDateValue? date) => date switch
    {
        { Kind: GedDateKind.Between or GedDateKind.Period } => date.ToYear is not 0 and < FirstNationalLegalizationYear,
        { Kind: GedDateKind.After } => false,
        { FromYear: not 0 and < FirstNationalLegalizationYear } => true,
        _ => false,
    };
}
