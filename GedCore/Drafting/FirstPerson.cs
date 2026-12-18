namespace GedCore.Drafting;

/// <summary>
/// The one person a draft may add without linking them to anyone: on a tree that holds no one, the declared person no
/// relation creates as a new spouse, child or parent. Every other new person is created by the relation that links them.
/// </summary>
internal static class FirstPerson
{
    /// <summary>The first person of an empty tree, or null when the tree holds people, the lookup cannot say, or the draft leaves other than one declared person uncreated.</summary>
    public static string? Of(IReadOnlyList<DraftFinding> findings, IDraftLookup? lookup) =>
        lookup?.HoldsPeople == false && Uncreated(findings) is [var only] ? only : null;

    static List<string> Uncreated(IReadOnlyList<DraftFinding> findings)
    {
        var created = findings.SelectMany(f => f.Relations).Where(r => r.CitesFinding).Select(r => r.Other).ToHashSet(StringComparer.Ordinal);
        return [.. findings.SelectMany(f => f.People).Select(p => p.Xref).Distinct(StringComparer.Ordinal).Where(x => !created.Contains(x))];
    }
}
