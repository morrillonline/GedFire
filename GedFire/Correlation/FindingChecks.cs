using System.Text.RegularExpressions;
using GedCore.Correlation;
using GedCore.Drafting;

namespace GedFire.Correlation;

/// <summary>
/// To-dos a finding raises on its own: each draftGaps entry the draft does not settle, each target birth or death whose date
/// or place disagrees with the tree's, and each woman a record names by her husband's surname on a record that is not a
/// birth or marriage, which gives her married name rather than her maiden name.
/// </summary>
public sealed partial class FindingChecks(IRecordHistory tree)
{
    static readonly string[] HusbandRoles = ["spouse", "husband", "head"];
    static readonly string[] MaidenNameEvents = ["birth", "marriage"];

    public void Check(CorrelationFinding finding, CorrelationDraftEntry entry)
    {
        OpenGaps(finding, entry);
        TreeConflicts(finding, entry);
        MarriedNames(finding, entry);
    }

    // correlate_finding closes a gap that names a placeholder the edit binds or drops, or that a relation links.
    static void OpenGaps(CorrelationFinding finding, CorrelationDraftEntry entry)
    {
        var settled = entry.Bind.Select(b => b.From).Concat(entry.Drop).Concat(finding.LinkedPlaceholders).ToHashSet(StringComparer.Ordinal);
        foreach (string gap in finding.Gaps.Where(g => !Xref().Matches(g).Any(m => settled.Contains(m.Value))))
            entry.Todo(TodoCodes.OpenGap, $"settle this gap (settleGaps) or leave it open: {gap}");
    }

    void TreeConflicts(CorrelationFinding finding, CorrelationDraftEntry entry)
    {
        const string Settle = "keep the better-supported value (factEdits replaceHeld when this finding's prevails) and say why in the fact's commentary (factEdits commentary).";
        foreach (var fact in finding.Draft.Facts.Where(f => f.Record == finding.Target && f.Tag is "BIRT" or "DEAT"
                     && f.ReplaceHeld is null && f.Withdraw is null && !f.CommentaryOnly))
        {
            if (tree.FactsOn(fact.Record, fact.Tag).FirstOrDefault() is not { } held) continue;
            if (FindingDates.Conflict(held.Date, fact.Date))
                entry.Todo(TodoCodes.TreeConflict, $"the finding's {fact.Tag} date \"{fact.Date}\" differs from the tree's \"{held.Date}\" on {fact.Record}: {Settle}");
            if (held.Place is not null && fact.Place is not null && !FindingPlaces.Agree(held.Place, fact.Place))
                entry.Todo(TodoCodes.TreeConflict, $"the finding's {fact.Tag} place \"{fact.Place}\" differs from the tree's \"{held.Place}\" on {fact.Record}: {Settle}");
        }
    }

    static void MarriedNames(CorrelationFinding finding, CorrelationDraftEntry entry)
    {
        if (finding.Record is not { } record || record.Event?.Type is not { } type
            || MaidenNameEvents.Any(e => type.Trim().Equals(e, StringComparison.OrdinalIgnoreCase))) return;
        var persons = record.Persons;
        for (int i = 0; i < persons.Count; i++)
        {
            var woman = persons[i];
            string surname = NameParts.Surname(woman.Name);
            if (woman.IsMale != false || surname.Length == 0) continue;
            bool byHusband = Enumerable.Range(0, persons.Count).Any(j => j != i && persons[j].IsMale != false
                && NameParts.Surname(persons[j].Name) == surname && IsHusband(record, i, j));
            if (byHusband)
                entry.Todo(TodoCodes.MarriedName,
                    $"{woman.Name} carries her husband's surname: on this {type} record it is her married name, not her maiden name; do not record it as her birth surname unless the record says so.");
        }
    }

    // Her husband by the record's roles (the father, for a mother) or by a spouse-of relationship it states.
    static bool IsHusband(Match.RecordDescription record, int woman, int man)
    {
        string? role = record.Persons[woman].Role?.Trim().ToLowerInvariant();
        string? his = record.Persons[man].Role?.Trim().ToLowerInvariant();
        bool byRole = role switch
        {
            "mother" => his == "father",
            "wife" or "spouse" => his is "subject" || HusbandRoles.Contains(his),
            "subject" => his is "spouse" or "husband",
            _ => false,
        };
        return byRole || record.Relationships.Any(r => r.Kind == Match.RecordRelationshipKind.SpouseOf
            && (r.From == woman && r.To == man || r.From == man && r.To == woman));
    }

    [GeneratedRegex(@"@[^@\s]+@")]
    private static partial Regex Xref();
}
