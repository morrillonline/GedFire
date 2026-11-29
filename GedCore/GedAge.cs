namespace GedCore;

/// <summary>
/// A genealogical age/duration in years, months, and days -- the same
/// notation an inscribed gravestone age or <c>date-calc --age</c> uses
/// ("63y 4m 2d"). Immutable value type; <see cref="ToString"/> always
/// prints all three canonical components with no leading zeroes, including
/// "0y 0m 0d" for a zero duration.
/// </summary>
public readonly record struct GedAge(int Years, int Months, int Days)
{
    public override string ToString() => $"{Years}y {Months}m {Days}d";

    /// <summary>
    /// Parse the <c>--age</c> grammar: one or more of "&lt;n&gt;y",
    /// "&lt;n&gt;m", "&lt;n&gt;d" in that order, separated by one ASCII
    /// space. Each component is optional, but present components must appear in y, m, d
    /// order with no repeats; each value is an unsigned base-10 integer with
    /// leading zeroes accepted. Throws <see cref="FormatException"/> for
    /// anything else, and <see cref="ArgumentOutOfRangeException"/> when
    /// months exceed 11 or days exceed 30 (the canonical remainder ranges
    /// <see cref="GedDate.Diff"/> produces) or years are negative.
    /// </summary>
    public static GedAge Parse(string text)
    {
        if (!TryParse(text, out var age, out string? error))
            throw new FormatException(error);
        return age;
    }

    public static bool TryParse(string? text, out GedAge age)
        => TryParse(text, out age, out _);

    static bool TryParse(string? text, out GedAge age, out string? error)
    {
        age = default;
        if (string.IsNullOrEmpty(text))
        {
            error = "age must not be blank.";
            return false;
        }

        string[] parts = text.Split(' ');
        if (parts.Any(p => p.Length == 0))
        {
            error = $"Invalid age '{text}': components must be separated by exactly one space, with no leading, trailing, or repeated spaces.";
            return false;
        }

        int? years = null, months = null, days = null;
        int lastUnit = -1; // 0=y, 1=m, 2=d

        foreach (string part in parts)
        {
            char unitChar = part[^1];
            int unitOrder = unitChar switch { 'y' => 0, 'm' => 1, 'd' => 2, _ => -1 };
            if (unitOrder < 0)
            {
                error = $"Invalid age component '{part}': expected an unsigned integer followed by 'y', 'm', or 'd'.";
                return false;
            }
            string digits = part[..^1];
            if (digits.Length == 0 || !digits.All(char.IsAsciiDigit))
            {
                error = $"Invalid age component '{part}': expected an unsigned integer followed by 'y', 'm', or 'd'.";
                return false;
            }
            if (unitOrder <= lastUnit)
            {
                error = $"Invalid age '{text}': components must appear in y, m, d order with no repeats.";
                return false;
            }
            lastUnit = unitOrder;

            if (!int.TryParse(digits, out int value))
            {
                error = $"Invalid age component '{part}': value out of range.";
                return false;
            }

            switch (unitOrder)
            {
                case 0: years = value; break;
                case 1: months = value; break;
                case 2: days = value; break;
            }
        }

        if (months is > 11)
        {
            error = $"Invalid age '{text}': months must be 0-11, got {months}.";
            return false;
        }
        if (days is > 30)
        {
            error = $"Invalid age '{text}': days must be 0-30, got {days}.";
            return false;
        }

        age = new GedAge(years ?? 0, months ?? 0, days ?? 0);
        error = null;
        return true;
    }
}
