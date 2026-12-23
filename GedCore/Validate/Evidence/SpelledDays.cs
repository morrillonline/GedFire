namespace GedCore.Validate.Evidence;

/// <summary>The days of the month a text writes in words: "first", "twenty sixth", or the older "six and twentieth".</summary>
internal static class SpelledDays
{
    static readonly string[] Ordinals =
    [
        "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth",
        "eleventh", "twelfth", "thirteenth", "fourteenth", "fifteenth", "sixteenth", "seventeenth", "eighteenth",
        "nineteenth", "twentieth",
    ];

    static readonly string[] Units = ["one", "two", "three", "four", "five", "six", "seven", "eight", "nine"];

    /// <summary>Each day the folded words state; the words of a compound state only the day they make together.</summary>
    public static IEnumerable<int> In(IReadOnlyList<string> words)
    {
        for (int i = 0; i < words.Count;)
        {
            var (day, length) = At(words, i);
            if (day > 0) yield return day;
            i += length;
        }
    }

    static (int Day, int Length) At(IReadOnlyList<string> words, int i)
    {
        string Word(int offset) => i + offset < words.Count ? words[i + offset] : "";

        if (Array.IndexOf(Units, Word(0)) + 1 is > 0 and var unit && Word(1) == "and" && TensOrdinal(Word(2)) is > 0 and var ordinalTens)
            return (ordinalTens + unit, 3);
        if (CardinalTens(Word(0)) is > 0 and var tens && Ordinal(Word(1)) is > 0 and < 10 and var last)
            return (tens + last, 2);
        return (TensOrdinal(Word(0)) is > 0 and var alone ? alone : Ordinal(Word(0)), 1);
    }

    static int Ordinal(string word) => Array.IndexOf(Ordinals, word) + 1;

    static int TensOrdinal(string word) => word switch { "twentieth" => 20, "thirtieth" => 30, _ => 0 };

    static int CardinalTens(string word) => word switch { "twenty" => 20, "thirty" => 30, _ => 0 };
}
