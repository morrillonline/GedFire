namespace GedFire.Gen;

public static class GedFamilyExtensions
{
    /// <summary>Whether the site writes a page for the family: it has children, and a parent for the page to be about.</summary>
    public static bool HasPage(this GedFamily fam) => fam.Children.Count > 0 && RegisterDocument.Anchor(fam) is not null;

    public static string Description(this GedFamily fam)
    {
        string h = fam.Husband?.Fullname ?? "";
        string w = fam.Wife != null ? fam.Wife.Wifename(fam.Husband) : "";
        if (h.Length == 0) return w;
        if (w.Length == 0) return h;
        return h + " and " + w;
    }

    /// <summary>A parent's name as this family's page shows it: a wife's carries her earlier married names.</summary>
    public static string ParentName(this GedFamily fam, GedIndividual parent) =>
        parent == fam.Husband ? parent.Husbandname() : parent.Wifename(fam.SpouseOf(parent));

    /// <summary>The husband, then the wife, leaving out one the family does not record.</summary>
    public static IEnumerable<GedIndividual> Parents(this GedFamily fam) =>
        new[] { fam.Husband, fam.Wife }.OfType<GedIndividual>();

    /// <summary>The couple as their cards name them, or the one parent of a family that records one.</summary>
    public static string CoupleName(this GedFamily fam) =>
        string.Join(" and ", fam.Parents().Select(fam.ParentName));

    /// <summary>The parents as the Register names them: "John and Mary (Smith) Doe", or the one parent recorded.</summary>
    public static string FamilyPhrase(this GedFamily fam)
    {
        if (fam.Husband is not { } husband)
            return fam.Wife is { } mother ? (mother.FirstMiddle() + " " + mother.LastName).Trim() : "";
        if (fam.Wife is not { } wife)
            return (husband.FirstMiddle() + " " + husband.LastName).Trim();
        string maiden = wife.SurnameUnknown ? "" : " (" + wife.LastName + ")";
        return husband.FirstMiddle() + " and " + wife.FirstMiddle() + maiden + " " + husband.LastName;
    }
}
