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

    /// <summary>"in Place, date" for an event, with the date's month and approximation spelled for prose.</summary>
    public static string EventString(GedEvent? e)
    {
        if (e == null) return "";
        string txt = e.Date;
        txt = txt.Replace("ABT.", "ca.").Replace("ABT", "ca.");
        foreach (var (from, to) in MonthMap)
            txt = txt.Replace(from, to);
        if (e.Place.Length > 0) txt = "in " + PlaceAbbr(e.Place) + (txt.Length > 0 ? ", " + txt : "");
        return txt;
    }

    public static string PlaceAbbr(string place)
    {
        foreach (var (full, abbr) in StateAbbr)
            place = place.Replace(full, abbr);
        return place;
    }
}
