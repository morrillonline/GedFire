namespace GedCore;

internal static class DualYear
{
    /// <summary>
    /// Resolve the right-hand (New Style) year of a dual-dated Gregorian year string ("1691/2" -> 1692,
    /// "1745/46" -> 1746): the right-hand digits replace the same number of trailing digits of the left-hand year,
    /// whatever the right-hand suffix's length. No Julian-to-Gregorian day offset is performed. Returns the value
    /// unchanged when no dual year is present; throws <see cref="FormatException"/> for a malformed year.
    /// </summary>
    public static int Resolve(string year)
    {
        ArgumentNullException.ThrowIfNull(year);
        int slash = year.IndexOf('/');
        if (slash < 0)
        {
            if (!int.TryParse(year, out int plain))
                throw new FormatException($"Not a valid year: '{year}'.");
            return plain;
        }

        string left = year[..slash];
        string right = year[(slash + 1)..];
        if (left.Length == 0 || right.Length == 0 || right.Length > left.Length ||
            !left.All(char.IsAsciiDigit) || !right.All(char.IsAsciiDigit))
        {
            throw new FormatException($"Not a valid dual-dated year: '{year}'.");
        }

        string resolved = left[..(left.Length - right.Length)] + right;
        if (!int.TryParse(resolved, out int iresolved))
            throw new FormatException($"Not a valid dual-dated year: '{year}'.");
        return iresolved;
    }
}
