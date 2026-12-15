using GedCore.Apply;

namespace GedCore.Drafting;

/// <summary>What one person's changeset is drafted from: the findings aimed at them and the notes written on them.</summary>
public sealed record PersonGroup(string Target, IReadOnlyList<DraftFinding> Findings, IReadOnlyList<DraftNote> Notes)
{
    /// <summary>The hardest identification among the findings; one that states no difficulty counts as low.</summary>
    public string Difficulty => Difficulties[Findings
        .Select(f => Array.IndexOf(Difficulties, ((string?)f.Argument?["difficulty"])?.ToLowerInvariant()))
        .DefaultIfEmpty(0).Max(rank => Math.Max(0, rank))];

    /// <summary>The cards the findings name, each once, in the order first named.</summary>
    public IReadOnlyList<string> Cards => [.. Findings.Select(f => f.Target.Card).OfType<string>().Distinct(StringComparer.Ordinal)];

    static readonly string[] Difficulties = ["low", "medium", "high"];
}

/// <summary>
/// Sorts findings and notes into one group per person, so each person's changeset can be drafted, reviewed and applied on
/// its own. A group is the findings that share a target, in the order the targets first appear. A note joins the group of
/// the person it is on, or of the finding that declares the new person it is on; a note on anyone else makes a group of
/// its own, after the others.
/// </summary>
public static class PersonGroups
{
    public static IReadOnlyList<PersonGroup> Of(IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote> notes)
    {
        var targets = findings.Select(f => f.Target.Xref).Distinct(StringComparer.Ordinal).ToList();
        var notesBy = notes.ToLookup(note => Owner(note.Record, findings), StringComparer.Ordinal);
        return [.. targets.Concat(notesBy.Select(g => g.Key)).Distinct(StringComparer.Ordinal)
            .Select(target => new PersonGroup(target, [.. findings.Where(f => f.Target.Xref == target)], [.. notesBy[target]]))];
    }

    // A new person is written by the changeset of the finding that declares them.
    static string Owner(string record, IReadOnlyList<DraftFinding> findings) =>
        Placeholder.IsPlaceholder(record) && findings.FirstOrDefault(f => f.People.Any(p => p.Xref == record)) is { } declaring
            ? declaring.Target.Xref
            : record;
}
