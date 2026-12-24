using System.Text.RegularExpressions;

namespace GedFire.Gen;

/// <summary>The name a shortened note gives an author: a person's surname, a body's whole name.</summary>
internal static partial class AuthorSurname
{
    static readonly HashSet<string> CorporateWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "of", "the", "society", "association", "department", "office", "church", "town", "city", "county", "state",
        "library", "archives", "parish", "clerk", "registry", "commission", "committee", "court", "bureau", "company", "co.", "inc.", "university",
    };

    static readonly HashSet<string> Particles = new(StringComparer.OrdinalIgnoreCase) { "van", "von", "de", "du", "la", "le" };

    /// <summary>Empty when the author names nobody.</summary>
    public static string Of(string author)
    {
        string name = Role().Replace(author.Trim(), "").Trim().TrimEnd(',');
        if (name.Length == 0 || name.StartsWith('[') || name is "Anonymous" or "Unknown") return "";
        if (name.Split(' ').Any(CorporateWords.Contains)) return name.TrimEnd('.');
        return string.Join(" and ", Conjunction().Split(name).Select(OfPerson));
    }

    static string OfPerson(string person)
    {
        string name = Suffix().Replace(person.Trim(), "");
        int comma = name.IndexOf(',');
        if (comma > 0) return name[..comma];

        string[] words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int first = words.Length - 1;
        while (first > 1 && Particles.Contains(words[first - 1])) first--;
        return string.Join(' ', words[first..]).TrimEnd('.');
    }

    [GeneratedRegex(@",?\s+(ed|eds|comp|comps|trans)\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex Role();

    [GeneratedRegex(@",?\s+(Jr\.?|Sr\.?|II|III|IV)$")]
    private static partial Regex Suffix();

    [GeneratedRegex(@"\s+(?:and|&)\s+")]
    private static partial Regex Conjunction();
}
