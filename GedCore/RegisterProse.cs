using System.Text.RegularExpressions;

namespace GedCore;

/// <summary>Running text spells out months, states and qualifiers; a list of facts abbreviates them, as the Register does.</summary>
public enum ProseForm { Text, List }

/// <summary>Dates and places as Register prose writes them: spelled out in running text, abbreviated in a list.</summary>
public static partial class RegisterProse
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

    // A date's qualifiers, spelled out in running text and abbreviated in a list.
    static readonly Dictionary<string, (string Text, string List)> Qualifiers = new(StringComparer.Ordinal)
    {
        ["ABT"] = ("about", "ca."), ["ABT."] = ("about", "ca."), ["EST"] = ("estimated", "est."), ["CAL"] = ("calculated", "calc."),
        ["BEF"] = ("before", "bef."), ["AFT"] = ("after", "aft."), ["BET"] = ("between", "bet."), ["AND"] = ("and", "and"),
        ["FROM"] = ("from", "from"), ["TO"] = ("to", "to"),
    };

    /// <summary>"in Place, date" for an event; either part may be empty.</summary>
    public static string Event(string date, string place, ProseForm form)
    {
        string when = Date(date, form);
        if (place.Length == 0) return when;
        return PlacePhrase(place, form) + (when.Length > 0 ? ", " + when : "");
    }

    // "in Salem, Mass."; a place that opens with its own preposition ("at sea") keeps it.
    static string PlacePhrase(string place, ProseForm form) =>
        OpensWithPreposition().IsMatch(place) ? Place(place, form) : "in " + Place(place, form);

    [GeneratedRegex(@"^(at|in|on|near|off|aboard|between)\s", RegexOptions.IgnoreCase)]
    private static partial Regex OpensWithPreposition();

    /// <summary>
    /// A GEDCOM date in running text ("14 February 1789", "about 1850") or in a list, where a month of more than five
    /// letters is abbreviated as the Register does ("14 Feb. 1789", "30 Sept. 1816", "ca. 1850").
    /// </summary>
    public static string Date(string date, ProseForm form) =>
        string.Join(' ', date.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => ProseWord(word, form)));

    static string ProseWord(string word, ProseForm form)
    {
        if (Qualifiers.TryGetValue(word, out var qualifier)) return form == ProseForm.Text ? qualifier.Text : qualifier.List;
        foreach (var (from, to) in MonthMap)
            if (word == from) return form == ProseForm.Text || to.Length <= 5 ? to : MonthAbbreviation(to);
        return word.Length == 2 && word[0] == '0' && char.IsDigit(word[1]) ? word[1..] : word;
    }

    static string MonthAbbreviation(string month) => month == "September" ? "Sept." : month[..3] + ".";

    /// <summary>A place as written in running text, or with its state abbreviated in a list.</summary>
    public static string Place(string place, ProseForm form) => form == ProseForm.Text ? place : PlaceAbbr(place);

    public static string PlaceAbbr(string place)
    {
        foreach (var (full, abbr) in StateAbbr)
            place = place.Replace(full, abbr);
        return place;
    }
}
