using GedCore.Correlation;
using GedCore.Drafting;
using GedFire.Match;

namespace GedFire.Correlation;

/// <summary>What draft_correlation proposes: an entry per finding drafted for, and the R7 groups for the caller.</summary>
public sealed record CorrelationDraft(IReadOnlyList<CorrelationDraftEntry> Entries, IReadOnlyList<NewPersonGroup> Groups);

/// <summary>How draft_correlation reads the findings: the study's surnames and how close a same-name survey row must be.</summary>
public sealed record CorrelationDraftOptions(StudySurnames? Study = null, int? SurveyYears = null);

/// <summary>
/// Drafts a correlation entry for each finding from match_record's result on its record: the bindings, the argument, and
/// the to-dos only the agent can settle. It never decides identity and never writes a finding.
/// </summary>
/// <param name="match">match_record on a record, its candidates already capped.</param>
public sealed class CorrelationDrafter(Func<RecordDescription, RecordMatchResult> match, IRecordHistory tree, CorrelationDraftOptions options)
{
    /// <param name="findings">The findings to draft for.</param>
    /// <param name="context">Other open findings, read only to compare dates and new people.</param>
    public CorrelationDraft Draft(IReadOnlyList<CorrelationFinding> findings, IReadOnlyList<CorrelationFinding> context)
    {
        var entries = findings.Select(DraftOne).ToList();
        var byId = entries.ToDictionary(e => e.Id, StringComparer.Ordinal);

        var conflicts = FindingDateConflicts.Find(findings.Concat(context));
        foreach (var entry in entries)
            foreach (string message in conflicts.GetValueOrDefault(entry.Id) ?? [])
                entry.Todo(TodoCodes.FindingConflict, message);

        var groups = NewPersonGroups.Find(Declarations(findings, context, byId));
        foreach (var group in groups) NewPersonGroups.Propose(group, byId);
        return new CorrelationDraft(entries, groups);
    }

    CorrelationDraftEntry DraftOne(CorrelationFinding finding)
    {
        var entry = new CorrelationDraftEntry(finding.Id);
        if (finding.Record is not { } record)
        {
            entry.Todo(TodoCodes.NoFocus, $"the finding has no record for match_record to judge: correlate it by hand, or rule it unmatched.");
            new FindingChecks(tree).Check(finding, entry);
            return entry;
        }

        var result = match(record);
        var focus = TargetFocus.Find(finding, result);
        new PlaceholderBinder(options.Study).Bind(finding, result, focus, entry);
        if (focus is not null) new ArgumentDrafter(options.SurveyYears).Draft(finding, result, focus, entry);
        TargetFocus.Check(finding, result, focus, entry);
        new FindingChecks(tree).Check(finding, entry);
        return entry;
    }

    // The new people the findings declare that the drafted entries neither bind nor drop.
    static List<NewPersonDeclaration> Declarations(
        IReadOnlyList<CorrelationFinding> findings, IReadOnlyList<CorrelationFinding> context, IReadOnlyDictionary<string, CorrelationDraftEntry> entries) =>
        [.. findings.Select(f => (f, false)).Concat(context.Select(f => (f, true)))
            .SelectMany(pair => pair.f.Draft.People
                .Where(p => !Settled(entries.GetValueOrDefault(pair.f.Id), p.Xref))
                .Select(p => new NewPersonDeclaration(pair.f.Id, p.Xref, p.Name, p.Sex, pair.Item2)))];

    static bool Settled(CorrelationDraftEntry? entry, string xref) =>
        entry is not null && (entry.Bind.Any(b => b.From == xref) || entry.Drop.Contains(xref));
}
