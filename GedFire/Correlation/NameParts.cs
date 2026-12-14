using GedCore;

namespace GedFire.Correlation;

/// <summary>A name as a finding or a record spells it, folded to lower-case letters for comparison.</summary>
public static class NameParts
{
    /// <summary>The surname: the text between the slashes, else the last word.</summary>
    public static string Surname(string? name)
    {
        var (given, surname) = GedNamePayload.Split(name);
        return surname is not null ? string.Join(' ', Words(surname)) : Words(given).LastOrDefault() ?? "";
    }

    /// <summary>The first given name: the first word before the slashes, or of a name with none, the first of several words.</summary>
    public static string FirstGiven(string? name)
    {
        var (given, surname) = GedNamePayload.Split(name);
        var words = Words(given);
        return surname is not null || words.Count > 1 ? words.FirstOrDefault() ?? "" : "";
    }

    /// <summary>The name's words, lower-cased, with anything but letters taken out.</summary>
    public static IReadOnlyList<string> Words(string? text) =>
        [.. new string([.. (text ?? "").Select(c => char.IsLetter(c) ? char.ToLowerInvariant(c) : ' ')])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>Two names spelled the same once case, spacing and the surname's slashes are ignored.</summary>
    public static bool Same(string? a, string? b) => Words(a).SequenceEqual(Words(b));
}

/// <summary>The surnames of a study; a name bears one when its surname is among them.</summary>
public sealed class StudySurnames(IEnumerable<string> surnames)
{
    readonly HashSet<string> _surnames = [.. surnames.Select(NameParts.Surname).Where(s => s.Length > 0)];

    public bool Bears(string? name) => _surnames.Contains(NameParts.Surname(name));
}
