namespace GedCore.Correlation;

/// <summary>Places as findings and the tree write them, compared part by part between the commas.</summary>
public static class FindingPlaces
{
    // A finding may name the country where the tree leaves it out, or the other way about.
    static readonly HashSet<string> Countries = new(StringComparer.Ordinal)
    {
        "UNITED STATES", "UNITED STATES OF AMERICA", "USA", "US", "U.S.A.", "U.S.", "UNITED KINGDOM", "UK", "CANADA",
    };

    /// <summary>
    /// The places agree when one's parts are an in-order subsequence of the other's: "Boscawen, New Hampshire" agrees with
    /// "Boscawen, Merrimack, New Hampshire", not with "Gilford, New Hampshire".
    /// </summary>
    public static bool Agree(string? a, string? b)
    {
        var x = Parts(a, ignoreCountry: false);
        var y = Parts(b, ignoreCountry: false);
        return x.Count <= y.Count ? IsSubsequence(x, y) : IsSubsequence(y, x);
    }

    /// <summary>The held place says everything the stated one does: the stated parts appear in it in order, the country ignored.</summary>
    public static bool Covers(string? held, string? stated) =>
        IsSubsequence(Parts(stated, ignoreCountry: true), Parts(held, ignoreCountry: true));

    static List<string> Parts(string? place, bool ignoreCountry) =>
        [.. (place ?? "").ToUpperInvariant().Split(',')
            .Select(part => string.Join(' ', part.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
            .Where(part => part.Length > 0 && !(ignoreCountry && Countries.Contains(part)))];

    static bool IsSubsequence(List<string> shorter, List<string> longer)
    {
        int matched = 0;
        foreach (string part in longer)
            if (matched < shorter.Count && shorter[matched] == part) matched++;
        return matched == shorter.Count;
    }
}
