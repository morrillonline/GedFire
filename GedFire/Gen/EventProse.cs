namespace GedFire.Gen;

/// <summary>Register-style abbreviations for the dates and places in running prose.</summary>
internal static class EventProse
{
    static readonly (string from, string to)[] MonthMap =
    [
        ("JAN","January"),("FEB","February"),("MAR","March"),("APR","April"),
        ("MAY","May"),("JUN","June"),("JUL","July"),("AUG","August"),
        ("SEP","September"),("OCT","October"),("NOV","November"),("DEC","December"),
    ];

    static readonly (string full, string abbr)[] StateAbbr =
    [
        ("Alabama","Ala."),("Arizona","Ariz."),("Arkansas","Ark."),
        ("California","Calif."),("Colorado","Colo."),("Connecticut","Conn."),
        ("Delaware","Del."),("Florida","Fla."),("Georgia","Ga."),
        ("Illinois","Ill."),("Indiana","Ind."),("Kansas","Kans."),
        ("Kentucky","Ky."),("Louisiana","La."),("Maryland","Md."),
        ("Massachusetts","Mass."),("Michigan","Mich."),("Minnesota","Minn."),
        ("Mississippi","Miss."),("Missouri","Mo."),("Montana","Mont."),
        ("Nebraska","Nebr."),("Nevada","Nev."),("New Hampshire","N.H."),
        ("New Jersey","N.J."),("New Mexico","N.Mex."),("New York","N.Y."),
        ("North Carolina","N.C."),("North Dakota","N.Dak."),("Oklahoma","Okla."),
        ("Oregon","Oreg."),("Pennsylvania","Pa."),("Rhode Island","R.I."),
        ("South Carolina","S.C."),("South Dakota","S.Dak."),("Tennessee","Tenn."),
        ("Texas","Tex."),("Vermont","Vt."),("Virginia","Va."),
        ("Washington","Wash."),("West Virginia","W.Va."),("Wisconsin","Wisc."),
        ("Wyoming","Wyo."),
    ];

    static readonly Dictionary<string, string> Qualifiers = new(StringComparer.Ordinal)
    {
        ["ABT"] = "ca.", ["ABT."] = "ca.", ["EST"] = "est.", ["CAL"] = "calc.", ["BEF"] = "bef.", ["AFT"] = "aft.",
        ["BET"] = "bet.", ["AND"] = "and", ["FROM"] = "from", ["TO"] = "to",
    };

    /// <summary>"in Place, date" for an event, with the date written for prose.</summary>
    public static string EventString(GedEvent? e)
    {
        if (e == null) return "";
        string txt = ProseDate(e.Date);
        if (e.Place.Length > 0) txt = "in " + PlaceAbbr(e.Place) + (txt.Length > 0 ? ", " + txt : "");
        return txt;
    }

    /// <summary>A GEDCOM date as Chicago writes it: "04 MAY 1915" reads "4 May 1915", "ABT 1850" reads "ca. 1850".</summary>
    public static string ProseDate(string date) =>
        string.Join(' ', date.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ProseWord));

    static string ProseWord(string word)
    {
        if (Qualifiers.TryGetValue(word, out string? qualifier)) return qualifier;
        foreach (var (from, to) in MonthMap)
            if (word == from) return to;
        return word.Length == 2 && word[0] == '0' && char.IsDigit(word[1]) ? word[1..] : word;
    }

    public static string PlaceAbbr(string place)
    {
        foreach (var (full, abbr) in StateAbbr)
            place = place.Replace(full, abbr);
        return place;
    }
}
