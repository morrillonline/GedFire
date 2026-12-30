using GedCore.Grammar;

namespace GedCore.Apply;

/// <summary>
/// What the generic structure ops may write: the standard structures where GEDCOM 7 puts them, and any extension. The
/// links, stamps and files that other ops keep consistent are left to those ops.
/// </summary>
internal static class StructureRules
{
    static readonly HashSet<(string, string)> Links =
        [("INDI", "FAMS"), ("INDI", "FAMC"), ("FAM", "HUSB"), ("FAM", "WIFE"), ("FAM", "CHIL")];

    public static bool IsExtension(string tag) => tag.StartsWith('_');

    public static string Context(string record, IEnumerable<PathStep> path) => string.Join(" ", path.Select(p => p.ToString()).Prepend(record));

    /// <summary>Why the structure at <paramref name="path"/> of a record is another op's to write, or null.</summary>
    public static string? Reserved(string recordType, IReadOnlyList<string> path)
    {
        if (path.Contains("CHAN")) return "CHAN is stamped by apply itself";
        if (recordType == "HEAD" && path is ["GEDC", ..]) return "HEAD.GEDC states the file's version";
        if (path is [var tag] && Links.Contains((recordType, tag)))
            return $"{tag} is one side of a family link; use the Spouse, Child or Parent ops";
        if (recordType == "OBJE" && path is ["FILE"]) return "a media object's files are written by createOrUpdateMedia";
        return null;
    }

    /// <summary>The type of <paramref name="tag"/> under a structure of <paramref name="parent"/>; null under or as an extension.</summary>
    public static string? TypeOf(string? parent, string tag, string context)
    {
        if (parent is null || IsExtension(tag)) return null;
        return Gedcom7Grammar.Child(parent, tag)
            ?? throw new OpRefusedException($"{context}: GEDCOM 7 has no {tag} there");
    }
}
