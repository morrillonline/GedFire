using GedFire.Match;

namespace GedFire.Correlation;

/// <summary>
/// The person match_record identifies the finding's target as, and the to-dos when that identification is not clean: no
/// such person, a verdict other than single for the target, a survey led by someone else, or a record with no anchor.
/// </summary>
public static class TargetFocus
{
    /// <summary>
    /// The record person match_record names the target for confidently, else ranks the target for; the record's subject
    /// is tried first. Null when match_record ranks the target for no one.
    /// </summary>
    public static RecordPersonMatch? Find(CorrelationFinding finding, RecordMatchResult match)
    {
        var persons = match.Persons.OrderBy(p => p.Index == finding.SubjectIndex ? -1 : p.Index).ToList();
        return persons.FirstOrDefault(p => p.ConfidentMatchXref == finding.Target)
               ?? persons.FirstOrDefault(p => p.Candidates.Any(c => c.Xref == finding.Target));
    }

    public static void Check(CorrelationFinding finding, RecordMatchResult match, RecordPersonMatch? focus, CorrelationDraftEntry entry)
    {
        string target = finding.Target;
        if (focus is null)
            entry.Todo(TodoCodes.NoFocus,
                $"match_record ranks the target {target} for no record person: confirm the target, re-aim it (target), or rule the finding unmatched.");
        else if (focus.Verdict != RecordVerdict.Single || focus.ConfidentMatchXref != target)
            entry.Todo(TodoCodes.VerdictNotSingle,
                $"match_record's verdict on {focus.Name} is {focus.Verdict}{(focus.ConfidentMatchXref is { } x ? $" for {x}" : "")}, not single for the target {target}: say in the argument why the target and not the leader, or change the verdict.");

        var surveyed = focus ?? match.Persons.FirstOrDefault(p => p.Index == finding.SubjectIndex);
        if (surveyed?.SameNameSurvey.FirstOrDefault(r => r.Outcome == "leading") is { } leader && leader.Xref != target)
            entry.Todo(TodoCodes.SurveyLeader,
                $"the survey's leader {leader.Xref} {leader.Name} is not the target {target}: add an exclusion that says why not, or re-aim the target.");

        if (focus is not null && focus.Candidates.FirstOrDefault(c => c.Xref == target)?.Anchors is not { Count: > 0 })
            entry.Todo(TodoCodes.NoAnchor,
                $"the record gives no anchor for {target}: write one from another captured record as {{class, text, finding}}, or rule the finding unmatched.");
    }
}
