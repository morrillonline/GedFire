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
