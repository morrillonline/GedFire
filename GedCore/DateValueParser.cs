namespace GedCore;

/// <summary>
/// Parses a raw GEDCOM DateValue per the 7.0.18 grammar: a plain date, an ABT/CAL/EST/BEF/AFT-qualified date,
/// a BET a AND b range, or a FROM a [TO b] / TO b period, optionally calendar-prefixed
/// (GREGORIAN/JULIAN/FRENCH_R/HEBREW; non-Gregorian calendars parse the year only, since their month names
/// differ) and epoch-suffixed (BCE, which negates the year and leaves the DateTime unrepresentable).
/// </summary>
internal static class DateValueParser
{
    public static readonly string[] CalendarKeywords = ["GREGORIAN", "JULIAN", "FRENCH_R", "HEBREW"];

    /// <summary>
    /// The leading GEDCOM date qualifier ("ABT 1780", "BEF 1854", "BET 1850 AND 1860", …), normalized, or null
    /// for an exact date. Consumers use it to widen matching tolerance for approximate or bounded dates.
    /// </summary>
    public static string? Qualifier(string? dateStr)
    {
        if (string.IsNullOrEmpty(dateStr)) return null;
        string tok = dateStr.TrimStart();
        int sp = tok.IndexOf(' ');
        if (sp > 0) tok = tok[..sp];
        return tok.ToUpperInvariant() switch
        {
            "ABT" or "ABOUT" => "ABT",
            "CAL"  => "CAL",
            "EST"  => "EST",
            "BEF"  => "BEF",
            "AFT"  => "AFT",
            "BET"  => "BET",
            "FROM" => "FROM",
            "TO"   => "TO",
            _ => null,
        };
    }

    /// <summary>The parsed value, or null for anything unparseable; this never throws.</summary>
    public static GedDateValue? Parse(string? dateStr)
    {
        if (string.IsNullOrEmpty(dateStr)) return null;
        string[] tokens = dateStr.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return null;
        // A privatized date (legacy FTM convention) never yields a value.
        if (tokens.Any(t => t.StartsWith("PRIVATE", StringComparison.OrdinalIgnoreCase)))
            return null;

        int i = 0;
        bool nonGregorian = false;
        if (i < tokens.Length && CalendarKeywords.Contains(tokens[i].ToUpperInvariant()))
        {
            nonGregorian = !tokens[i].Equals("GREGORIAN", StringComparison.OrdinalIgnoreCase);
            i++;
        }

        string kw = i < tokens.Length ? tokens[i].TrimEnd('.').ToUpperInvariant() : "";

        return kw switch
        {
            "BET" => ParseBetween(tokens, i, nonGregorian),
            "FROM" => ParseFrom(tokens, i, nonGregorian),
            "TO" => ParseTo(tokens, i, nonGregorian),
            "ABT" or "ABOUT" or "CAL" or "EST" or "BEF" or "AFT" => ParseQualified(tokens, i, kw, nonGregorian),
            _ => ParseExact(tokens, i, nonGregorian),
        };
    }

    static GedDateValue? ParseBetween(string[] tokens, int i, bool nonGregorian)
    {
        int andIdx = IndexOfKeyword(tokens, i + 1, "AND");
        if (andIdx < 0) return null;
        var from = ParseDatePart(tokens, i + 1, andIdx, nonGregorian);
        var to = ParseDatePart(tokens, andIdx + 1, tokens.Length, nonGregorian);
        if (from.Year == 0 && to.Year == 0) return null;
        return new GedDateValue(GedDateKind.Between, from.Date, to.Date, from.Year, to.Year);
    }

    static GedDateValue? ParseFrom(string[] tokens, int i, bool nonGregorian)
    {
        int toIdx = IndexOfKeyword(tokens, i + 1, "TO");
        int fromEnd = toIdx >= 0 ? toIdx : tokens.Length;
        var from = ParseDatePart(tokens, i + 1, fromEnd, nonGregorian);
        var to = toIdx >= 0
            ? ParseDatePart(tokens, toIdx + 1, tokens.Length, nonGregorian)
            : (Date: (DateTime?)null, Year: 0);
        if (from.Year == 0 && to.Year == 0) return null;
        return new GedDateValue(GedDateKind.Period, from.Date, to.Date, from.Year, to.Year);
    }

    static GedDateValue? ParseTo(string[] tokens, int i, bool nonGregorian)
    {
        var to = ParseDatePart(tokens, i + 1, tokens.Length, nonGregorian);
        if (to.Year == 0) return null;
        return new GedDateValue(GedDateKind.Period, null, to.Date, 0, to.Year);
    }

    static GedDateValue? ParseQualified(string[] tokens, int i, string keyword, bool nonGregorian)
    {
        var kind = keyword switch
        {
            "ABT" or "ABOUT" => GedDateKind.About,
            "CAL" => GedDateKind.Calculated,
            "EST" => GedDateKind.Estimated,
            "BEF" => GedDateKind.Before,
            "AFT" => GedDateKind.After,
            _ => GedDateKind.Exact,
        };
        var from = ParseDatePart(tokens, i + 1, tokens.Length, nonGregorian);
        if (from.Year == 0) return null;
        return new GedDateValue(kind, from.Date, null, from.Year, 0);
    }

    static GedDateValue? ParseExact(string[] tokens, int i, bool nonGregorian)
    {
        var from = ParseDatePart(tokens, i, tokens.Length, nonGregorian);
        if (from.Year == 0) return null;
        return new GedDateValue(GedDateKind.Exact, from.Date, null, from.Year, 0);
    }

    static int IndexOfKeyword(string[] tokens, int start, string keyword)
    {
        for (int i = start; i < tokens.Length; i++)
            if (tokens[i].Equals(keyword, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    /// <summary>
    /// Parse one date phrase (day/month/year tokens in <paramref name="start"/>..<paramref name="end"/>, GEDCOM
    /// order) into a DateTime (when it fully resolves) and a year (which survives even a partial or unparseable
    /// date, e.g. an unrecognized month token). A trailing BCE epoch negates the year and leaves the DateTime null.
    /// </summary>
    static (DateTime? Date, int Year) ParseDatePart(string[] tokens, int start, int end, bool nonGregorian)
    {
        bool bce = end > start && tokens[end - 1].Equals("BCE", StringComparison.OrdinalIgnoreCase);
        if (bce) end--;

        string day = "", month = "", year = "";
        for (int idx = start; idx < end; idx++)
        {
            string token = tokens[idx];
            if (IsAboutQualifier(token)) continue;
            if (year == "") year = token;
            else if (month == "") { month = year; year = token; }
            else if (day == "") { day = month; month = year; year = token; }
        }
        if (year == "") return (null, 0);

        // Dual date "1745/46" (Julian 1745 = Gregorian 1746): century prefix of the left year + the post-slash
        // right year. Too short to carry a century ("5/6") is unparseable rather than a crash.
        int slash = year.IndexOf('/');
        string yearForDate = year;
        if (slash >= 0)
        {
            if (slash < 2) return (null, 0);
            yearForDate = year[..(slash - 2)] + year[(slash + 1)..];
            year = year[..slash];   // FromYear/ToYear keep the left/old-style year
        }

        if (!int.TryParse(year, out int iyear) || iyear <= 0 || year.Length > 4) return (null, 0);
        if (bce) return (null, -iyear);
        if (nonGregorian) return (null, iyear);   // year only — calendar's month names differ

        if (!int.TryParse(yearForDate, out int iyearForDate)) return (null, iyear);
        try
        {
            int iday = day != "" ? int.Parse(day) : 1;
            int imonth = month != "" ? GedMonths.Number(month) : 1;
            if (imonth == 0) return (null, iyear);
            return (new DateTime(iyearForDate, imonth, iday), iyear);
        }
        catch { return (null, iyear); }
    }

    // Matched exactly: StartsWith("AB") would swallow any token that merely began with those letters.
    static bool IsAboutQualifier(string token) =>
        token.Equals("ABT",   StringComparison.OrdinalIgnoreCase) ||
        token.Equals("ABT.",  StringComparison.OrdinalIgnoreCase) ||
        token.Equals("ABOUT", StringComparison.OrdinalIgnoreCase);
}
