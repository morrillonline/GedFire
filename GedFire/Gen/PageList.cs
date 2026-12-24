using System.Text.RegularExpressions;

namespace GedFire.Gen;

/// <summary>Joins the pages of one source as Chicago does: commas within a volume, semicolons between volumes.</summary>
internal static partial class PageList
{
    /// <summary>True for a location made only of page numbers, with or without a volume.</summary>
    public static bool Is(string location) => Location().IsMatch(location);

    /// <summary>Combines locations for which <see cref="Is"/> holds.</summary>
    public static string Join(IEnumerable<string> locations) => string.Join("; ", locations
        .Select(l => Location().Match(l))
        .GroupBy(m => m.Groups["volume"].Value)
        .OrderBy(volume => Number(volume.Key))
        .Select(volume => (volume.Key.Length > 0 ? volume.Key + ":" : "") + string.Join(", ", volume
            .SelectMany(m => m.Groups["pages"].Value.Split(", "))
            .Distinct()
            .OrderBy(Number))));

    // The number a volume or page range starts with.
    static int Number(string text) => int.TryParse(text.Split('-', '–')[0], out int number) ? number : 0;

    [GeneratedRegex(@"^(?:(?<volume>\d{1,4}):)?(?<pages>\d{1,6}(?:[-–]\d{1,6})?(?:, \d{1,6}(?:[-–]\d{1,6})?)*)$")]
    private static partial Regex Location();
}
