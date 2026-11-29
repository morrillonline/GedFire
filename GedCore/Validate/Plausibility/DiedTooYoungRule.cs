namespace GedCore.Validate.Plausibility;

/// <summary>GEN114: a person who died at 8 or younger yet has a marriage or child recorded.</summary>
internal sealed class DiedTooYoungRule : IPlausibilityRule
{
    const int MaxDeathAgeForMarriageOrChildren = 8;

    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var indi in context.Individuals)
        {
            if (indi.Xref is null) continue;
            int? birth = EventYear.Of(indi.FirstChild("BIRT"));
            int? death = EventYear.Of(indi.FirstChild("DEAT"));
            if (birth is not int birthYear || death is not int deathYear) continue;

            int age = deathYear - birthYear;
            if (age > MaxDeathAgeForMarriageOrChildren) continue;

            bool hasMarriageOrChild = indi.ChildrenByTag("FAMS")
                .Select(f => context.FindFamily(f.Value))
                .Any(fam => fam is not null &&
                    (fam.FirstChild("MARR") is not null || fam.ChildrenByTag("CHIL").Any(c => c.Value != GedRecord.VoidPointer)));

            if (hasMarriageOrChild)
                diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN114",
                    $"{indi.Xref} died at age {age} ({deathYear}) but has a marriage or child recorded", indi.Xref, "DEAT"));
        }
    }
}
