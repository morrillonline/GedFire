using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GedCore.Validate.Evidence;

/// <summary>
/// The text a write cites, as words and numeric dates. Words are maximal runs of letters or digits; every comparison
/// ignores case and diacritics.
/// </summary>
internal sealed partial class CitedText
{
    sealed record NumericDate(int First, int Second, int Year, bool FullYear)
    {
        public bool InYear(int year) => FullYear ? Year == year : Year == year % 100;
    }

    static readonly string[] MonthNames =
        ["january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december"];

    readonly HashSet<string> _words;
    readonly List<NumericDate> _dates;
    readonly HashSet<int> _spelledDays;

    public CitedText(IEnumerable<string?> texts)
    {
        var folded = texts.OfType<string>().Select(Fold).ToList();
        _words = [.. folded.SelectMany(WordsOfFolded)];
        _spelledDays = [.. folded.SelectMany(t => SpelledDays.In([.. WordsOfFolded(t)]))];
        _dates = [.. folded.SelectMany(t => NumericDatePattern().Matches(t)).Select(m => new NumericDate(
            int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), m.Groups[3].Length == 4))];
    }

    public bool IsEmpty => _words.Count == 0;

    public bool HasWord(string word) => _words.Contains(Fold(word));

    public IEnumerable<string> AllWords => _words;

    public bool HasYear(int year) =>
        _words.Contains(year.ToString(CultureInfo.InvariantCulture)) || _dates.Any(d => d.InYear(year));

    public bool HasMonth(int month, int year) =>
        MonthWords(month).Any(_words.Contains) || _dates.Any(d => d.InYear(year) && (d.First == month || d.Second == month));

    public bool HasDay(int day, int year) =>
        _spelledDays.Contains(day)
        || _words.Any(w => DayWord().Match(w) is { Success: true } m && int.Parse(m.Groups[1].Value) == day)
        || _dates.Any(d => d.InYear(year) && (d.First == day || d.Second == day));

    /// <summary>The month's English name and its 3- and 4-letter abbreviations, such as "sep" and "sept".</summary>
    static IEnumerable<string> MonthWords(int month)
    {
        string name = MonthNames[month - 1];
        return new[] { name, name[..3], name.Length > 4 ? name[..4] : name }.Distinct();
    }

    /// <summary>The text with case folded and diacritics removed.</summary>
    public static string Fold(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c);
        return builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    /// <summary>The words of a text, folded.</summary>
    public static IEnumerable<string> Words(string? text) => text is null ? [] : WordsOfFolded(Fold(text));

    static IEnumerable<string> WordsOfFolded(string folded) => WordPattern().Matches(folded).Select(m => m.Value);

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordPattern();

    // M/D/YY[YY] with /, . or - between the parts and an optional ' before the year: "6/26-'45".
    [GeneratedRegex(@"(?<!\d)(\d{1,2})\s*[/.\-]\s*(\d{1,2})\s*[/.\-]\s*'?(\d{4}|\d{2})(?!\d)")]
    private static partial Regex NumericDatePattern();

    [GeneratedRegex(@"^0*(\d{1,2})(st|nd|rd|th)?$")]
    private static partial Regex DayWord();
}
