using System.Text.RegularExpressions;

namespace GedCore.Matching;

/// <summary>
/// Reads a place as the jurisdictions it names, ignoring spelling noise that does not change the place: case, hyphens,
/// runs of whitespace, trailing periods, and a trailing County, Co. or Parish. Abbreviations are left alone.
/// </summary>
public static partial class PlaceNormalizer
{
    public static IReadOnlyList<string> Jurisdictions(string? place) =>
        string.IsNullOrWhiteSpace(place) ? [] : [.. place.Split(',').Select(Jurisdiction).Where(j => j.Length > 0)];

    /// <summary>The jurisdictions as one name-normalized string, for substring matching.</summary>
    public static string ForMatching(string? place) => PersonNameNormalizer.Normalize(string.Join(' ', Jurisdictions(place)));

    /// <summary>True when the two places are the same, or <paramref name="a"/> names every jurisdiction of <paramref name="b"/>, in the same order, and more: "Oakland, Kennebec, Maine" supersedes "Oakland, Maine" and "Maine".</summary>
    public static bool Supersedes(string a, string b)
    {
        var pa = Jurisdictions(a);
        var pb = Jurisdictions(b);
        if (pb.Count > pa.Count) return false;

        int next = 0;
        foreach (string jurisdiction in pa)
            if (next < pb.Count && jurisdiction == pb[next]) next++;
        return next == pb.Count;
    }

    static string Jurisdiction(string text)
    {
        string spaced = WhiteSpace().Replace(text.Replace('-', ' '), " ").Trim().TrimEnd('.').TrimEnd().ToUpperInvariant();
        return CountyWord().Replace(spaced, "").TrimEnd('.');
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();

    // Only after a name, so a jurisdiction that is just "County" is kept.
    [GeneratedRegex(@"(?<=\S)\s+(COUNTY|CO|PARISH)$")]
    private static partial Regex CountyWord();
}
