namespace GedCore.Validate.Plausibility;

/// <summary>A family's partners and the children linked to it by birth: not as adopted or fostered.</summary>
internal sealed record BirthFamily(GedRecord Record, IReadOnlyList<string> Partners, IReadOnlyList<GedRecord> Children)
{
    public static IEnumerable<BirthFamily> All(PlausibilityContext context) =>
        context.Families.Where(f => f.Xref is not null).Select(family => new BirthFamily(
            family,
            [.. Pointers(family, "HUSB", "WIFE").Where(x => context.FindIndividual(x) is not null).Distinct()],
            [.. Pointers(family, "CHIL").Select(context.FindIndividual).OfType<GedRecord>().Where(c => IsBirthLink(c, family.Xref!))]));

    static IEnumerable<string> Pointers(GedRecord record, params string[] tags) =>
        record.Children.Where(c => tags.Contains(c.Tag) && c.IsPointerValue).Select(c => c.Value);

    static bool IsBirthLink(GedRecord child, string family) =>
        !child.ChildrenByTag("FAMC").Any(f => f.Value == family
            && f.FirstChild("PEDI")?.Value.ToUpperInvariant() is "ADOPTED" or "FOSTER");
}
