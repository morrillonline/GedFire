namespace GedCore;

/// <summary>Month names as GEDCOM spells them.</summary>
internal static class GedMonths
{
    static readonly string[] Abbreviations =
        ["JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"];

    /// <summary>The 1-based month a token names by its first three letters, or 0 when it names none.</summary>
    public static int Number(string token)
    {
        for (int month = 0; month < Abbreviations.Length; month++)
            if (token.StartsWith(Abbreviations[month], StringComparison.OrdinalIgnoreCase))
                return month + 1;
        return 0;
    }

    public static string Abbreviation(int month) => Abbreviations[month - 1];
}
