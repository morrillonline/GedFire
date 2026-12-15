using System.Text.Json.Nodes;

namespace GedCore.Drafting;

/// <summary>
/// What an author writes one person's life story from: what each finding still owed a biography records, in the terms of the
/// changeset's findings table, and the notes the tree already holds on the person.
/// </summary>
public sealed record BiographyBrief(string Record, string? Name, JsonArray Findings, IReadOnlyList<string> HeldNotes);

/// <summary>
/// The biographies a draft still owes: each finding declared for a biography that no note entry cites yet. Such a finding
/// is not refused. Its facts are drafted without the biography, an open decision names it, and the person's brief gives the
/// author what to write the notes from; drafting again with the notes owes nothing.
/// </summary>
public sealed class OwedBiographies
{
    readonly IReadOnlyList<DraftFinding> _owed;

    OwedBiographies(IReadOnlyList<DraftFinding> owed) => _owed = owed;

    public static OwedBiographies Of(IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote> notes)
    {
        var cited = CitedBy(notes);
        return new OwedBiographies([.. findings.Where(f => f.IsForBiography && !cited.Contains(f.Id))]);
    }

    /// <summary>The people owed a biography, in the order their findings were given.</summary>
    public IReadOnlyList<string> Records => [.. _owed.Select(f => f.Target.Xref).Distinct(StringComparer.Ordinal)];

    /// <summary>The open decision that the person's biography is owed, naming its findings; null when none is.</summary>
    public DraftDecision? Decision(string record, IPersonNames names)
    {
        var owed = For(record);
        if (owed.Count == 0) return null;
        string who = names.PersonName(record) is { } name ? $"{GedNamePayload.Plain(name)} ({record})" : record;
        string findings = owed.Count == 1 ? "1 biography finding" : $"{owed.Count} biography findings";
        return new DraftDecision(DraftDecisionKinds.Open,
            $"biography owed: no note cites {findings} on {who}, so the facts are drafted without the biography; write the notes from the brief and draft again with them",
            [.. owed.Select(f => f.Id)]);
    }

    /// <summary>The person's brief; null when no biography is owed them.</summary>
    public BiographyBrief? Brief(string record, IPersonNames names, IRecordHistory history)
    {
        var owed = For(record);
        return owed.Count == 0
            ? null
            : new BiographyBrief(record, names.PersonName(record) is { } name ? GedNamePayload.Plain(name) : null,
                new JsonArray([.. owed.Select(FindingEvidence.Summary)]), history.NotesOn(record));
    }

    /// <summary>
    /// The findings as one changeset drafts them beside <paramref name="notes"/>: a biography finding those notes do not
    /// cite is drafted for its facts alone, and one that asserts nothing is left out, to be cited.
    /// </summary>
    public static IReadOnlyList<DraftFinding> WithoutBiography(IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote> notes)
    {
        var cited = CitedBy(notes);
        return [.. findings.Where(f => !f.IsForBiography || cited.Contains(f.Id) || f.HasClaims)
            .Select(f => f.IsForBiography && !cited.Contains(f.Id) ? f with { Purpose = null } : f)];
    }

    List<DraftFinding> For(string record) => [.. _owed.Where(f => f.Target.Xref == record)];

    static HashSet<string> CitedBy(IReadOnlyList<DraftNote> notes) =>
        notes.SelectMany(n => n.Cites).Select(c => c.Finding).OfType<string>().ToHashSet(StringComparer.Ordinal);
}
