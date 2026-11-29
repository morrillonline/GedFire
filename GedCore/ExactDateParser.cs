namespace GedCore;

/// <summary>
/// Parses the exact day-month-year dates that date identity and date-calc need. Deliberately narrower than
/// <see cref="DateValueParser"/>: no qualifiers, ranges, periods or BCE epochs, so that general-purpose parsing
/// succeeding never implies a value is precise enough for arithmetic.
/// </summary>
internal static class ExactDateParser
{
    /// <summary>
    /// The canonical identity of an exact, fully specified day-month-year date (optional calendar prefix, no
    /// qualifier, range, period or BCE epoch), or null for anything else, so a caller's rule simply does not
    /// trigger rather than guessing. Day padding is insignificant, an omitted calendar means Gregorian, a dual
    /// year uses its resolved right-hand year, and no cross-calendar conversion is invented.
    /// </summary>
    public static GedDate.ExactDateIdentity? Identity(string? dateStr)
    {
        if (string.IsNullOrWhiteSpace(dateStr)) return null;
        string[] tokens = dateStr.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        string calendar = "GREGORIAN";
        int i = 0;
        if (i < tokens.Length && DateValueParser.CalendarKeywords.Contains(tokens[i].ToUpperInvariant()))
        {
            calendar = tokens[i].ToUpperInvariant();
            i++;
        }

        // Exactly day, month, year must remain: a qualifier keyword, a BET/FROM/TO range or period, a BCE suffix
        // or a partial date all leave a token count or shape that fails below, so they return null.
        if (tokens.Length - i != 3) return null;

        if (!TryParseDay(tokens[i], out int day)) return null;

        int month = GedMonths.Number(tokens[i + 1]);
        if (month == 0) return null;

        string yearToken = tokens[i + 2];
        int year;
        if (yearToken.Contains('/'))
        {
            try { year = DualYear.Resolve(yearToken); }
            catch (FormatException) { return null; }
        }
        else if (!TryParsePlainYear(yearToken, out year))
            return null;

        return new GedDate.ExactDateIdentity(calendar, day, month, year);
    }

    /// <summary>
    /// Parse "D MON YYYY" into a day, 1-based month and year, with no calendar prefix, qualifier, BCE suffix or
    /// (unless <paramref name="allowDualYear"/>) dual-dated year. No <see cref="DateTime"/> is constructed, so a
    /// caller that needs only the resolved year never fails on a combination .NET's calendar rejects.
    /// </summary>
    public static bool TryParse(
        string? input, bool allowDualYear, out int day, out int month, out int year, out string? error)
    {
        day = 0; month = 0; year = 0;
        if (string.IsNullOrWhiteSpace(input))
        {
            error = "date must not be blank.";
            return false;
        }

        string[] tokens = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length != 3)
        {
            error = $"'{input}' is not an exact day-month-year Gregorian date (expected \"D MON YYYY\").";
            return false;
        }

        if (!TryParseDay(tokens[0], out day))
        {
            error = $"'{tokens[0]}' is not a valid day (expected 1-31).";
            return false;
        }

        month = GedMonths.Number(tokens[1]);
        if (month == 0)
        {
            error = $"'{tokens[1]}' is not a recognized GEDCOM month abbreviation.";
            return false;
        }

        return TryParseYear(input, tokens[2], allowDualYear, out year, out error);
    }

    static bool TryParseYear(string input, string yearToken, bool allowDualYear, out int year, out string? error)
    {
        year = 0;
        if (yearToken.Contains('/'))
        {
            if (!allowDualYear)
            {
                error = $"'{input}' has a dual-dated year; only --op normalize accepts that form.";
                return false;
            }
            try
            {
                year = DualYear.Resolve(yearToken);
            }
            catch (FormatException ex)
            {
                error = ex.Message;
                return false;
            }
        }
        else if (!TryParsePlainYear(yearToken, out year))
        {
            error = $"'{yearToken}' is not a valid year.";
            return false;
        }

        error = null;
        return true;
    }

    static bool TryParseDay(string token, out int day) =>
        int.TryParse(token, out day) && day is >= 1 and <= 31 && token.All(char.IsAsciiDigit);

    static bool TryParsePlainYear(string token, out int year) =>
        int.TryParse(token, out year) && year >= 1 && token.Length <= 4 && token.All(char.IsAsciiDigit);
}
