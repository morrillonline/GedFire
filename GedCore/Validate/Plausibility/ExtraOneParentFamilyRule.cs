namespace GedCore.Validate.Plausibility;

/// <summary>
/// GEN307: a family with one parent and a child by birth, whose parent is a spouse in another family: it says the child
/// is by someone else. Commentary does not clear it; a second partner, who may be unnamed, or one family does.
/// </summary>
internal sealed class ExtraOneParentFamilyRule : IPlausibilityRule
{
    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        var families = BirthFamily.All(context).ToList();
        var spouseIn = families.SelectMany(f => f.Partners.Select(p => (Person: p, Family: f.Record.Xref!)))
            .ToLookup(p => p.Person, p => p.Family, StringComparer.Ordinal);

        foreach (var family in families.Where(f => f.Partners.Count == 1 && f.Children.Count > 0))
        {
            string parent = family.Partners[0], xref = family.Record.Xref!;
            var others = spouseIn[parent].Where(x => x != xref).ToList();
            if (others.Count == 0) continue;
            diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Error, "GEN307",
                $"{xref} gives {parent} a one-parent family, but {parent} is also a spouse in {string.Join(", ", others)}: " +
                "put the child in the right one of those, or add the second partner, who may be unnamed", xref, "FAM")
            {
                Identity = parent,
            });
        }
    }
}
