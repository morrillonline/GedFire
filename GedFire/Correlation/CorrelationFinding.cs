using GedCore.Drafting;
using GedFire.Mcp;
using GedFire.Match;

namespace GedFire.Correlation;

/// <summary>One finding as draft_correlation reads it: its draft, its record, and its open gaps.</summary>
public sealed record CorrelationFinding(string Id, DraftFinding Draft, RecordDescription? Record, IReadOnlyList<string> Gaps)
{
    public string Target => Draft.Target.Xref;

    /// <summary>The record person the finding is about: the one in the subject's role, else the first.</summary>
    public int SubjectIndex => Record is null ? 0
        : Math.Max(0, Record.Persons.ToList().FindIndex(p => string.Equals(p.Role, "subject", StringComparison.OrdinalIgnoreCase)));

    /// <summary>The index of the record person the placeholder stands for (record.persons[].placeholder); null when none does.</summary>
    public int? RecordIndexOf(string placeholder) =>
        Record?.Persons.Select((p, i) => (p, i)).Where(x => x.p.Placeholder == placeholder).Select(x => (int?)x.i).FirstOrDefault();

    /// <summary>The placeholders a link of the draft places, which correlate_finding counts as settled.</summary>
    public IEnumerable<string> LinkedPlaceholders =>
        Draft.Relations.Where(r => !r.IsRemoval)
            .SelectMany(r => new[] { r.Person, r.Other, r.Husb, r.Wife })
            .OfType<string>().Where(GedCore.Correlation.DraftXrefs.IsPlaceholder);

    /// <summary>The finding read from its file; null with the reason when it cannot be drafted for.</summary>
    public static CorrelationFinding? From(FindingFile file, out string? reason)
    {
        reason = file.IsConsumed ? $"consumed: changeset {file.Consumed[0].Changeset} wrote its claims to the tree on {file.Consumed[0].On}"
            : file.Verdict is { } verdict ? $"already correlated (verdict {verdict})"
            : file.Draft is null ? "has no draft"
            : file.IsDeadEnd ? "is a dead end, a search that found nothing, which is never correlated"
            : null;
        if (reason is not null) return null;
        RecordDescription? record = null;
        if (file.Record is { } slot)
            MatchRecordRequestReader.TryRead(Member(slot, "persons"), Member(slot, "relationships"), Member(slot, "event"), default, out record, out _);
        return new CorrelationFinding(file.Draft!.Id, file.Draft, record, file.Gaps);
    }

    static System.Text.Json.JsonElement Member(System.Text.Json.JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value : default;
}
