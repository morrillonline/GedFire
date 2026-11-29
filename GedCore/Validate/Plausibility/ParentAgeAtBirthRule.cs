namespace GedCore.Validate.Plausibility;

/// <summary>GEN102: a parent too young or too old at a child's birth.</summary>
internal sealed class ParentAgeAtBirthRule : IPlausibilityRule
{
    const int MotherMinAge = 17, MotherMaxAge = 50, FatherMinAge = 18, FatherMaxAge = 65;

    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        foreach (var fam in context.Families)
        {
            string? husbXref = fam.FirstChild("HUSB")?.Value;
            string? wifeXref = fam.FirstChild("WIFE")?.Value;
            int? fatherBirth = BirthYear(context, husbXref);
            int? motherBirth = BirthYear(context, wifeXref);

            foreach (var chilLink in fam.ChildrenByTag("CHIL"))
            {
                var child = context.FindIndividual(chilLink.Value);
                if (child is null) continue;
                int? childBirth = EventYear.Of(child.FirstChild("BIRT"));
                if (childBirth is null) continue;

                CheckParentAge(diagnostics, fam, chilLink.Value, childBirth.Value,
                    motherBirth, "mother", wifeXref, MotherMinAge, MotherMaxAge);
                CheckParentAge(diagnostics, fam, chilLink.Value, childBirth.Value,
                    fatherBirth, "father", husbXref, FatherMinAge, FatherMaxAge);
            }
        }
    }

    static void CheckParentAge(
        ICollection<GedDiagnostic> diagnostics, GedRecord fam, string childXref, int childBirthYear,
        int? parentBirthYear, string role, string? parentXref, int min, int max)
    {
        if (parentBirthYear is not int parentBirth || parentXref is null || parentXref == GedRecord.VoidPointer) return;
        int age = childBirthYear - parentBirth;
        if (age < min || age > max)
            diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN102",
                $"{role} {parentXref} was {age} at {childXref}'s birth ({childBirthYear}), outside {min}-{max}",
                fam.Xref, "CHIL"));
    }

    static int? BirthYear(PlausibilityContext context, string? xref) =>
        context.FindIndividual(xref) is { } person ? EventYear.Of(person.FirstChild("BIRT")) : null;
}
