namespace GedFire.Gen;

public static class GedFamilyExtensions
{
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

    public static string FamilyPhrase(this GedFamily fam)
    {
        string s = "";
        if (fam.Husband != null)
        {
            s += fam.Husband.FirstMiddle();
            if (fam.Wife != null) s += " and ";
        }
        if (fam.Wife != null)
        {
            s += fam.Wife.FirstMiddle() + " ";
            if (!fam.Wife.SurnameUnknown)
                s += "(" + fam.Wife.LastName + ") ";
        }
        if (fam.Husband != null)
            s += fam.Husband.LastName;
        return s;
    }
}
