using GedCore.Correlation;
using GedFire.Match;

namespace GedFire.Correlation;

/// <summary>
/// Binds each of a finding's new people to the tree person match_record names for the record person it stands for: the
/// confident match of a single verdict, else the target's matched kin of that record person. Each binding is proposed for
/// the agent to confirm; a placeholder left unbound gets a to-do saying why. With study surnames, a parent of a subject
/// outside the study who bears none either is proposed for drop.
/// </summary>
public sealed class PlaceholderBinder(StudySurnames? study)
{
    public void Bind(CorrelationFinding finding, RecordMatchResult match, RecordPersonMatch? focus, CorrelationDraftEntry entry)
    {
        var kin = focus?.Candidates.FirstOrDefault(c => c.Xref == finding.Target)?.MatchedKin ?? [];
        var taken = new HashSet<string>(StringComparer.Ordinal) { finding.Target };
        foreach (var person in finding.Draft.People)
        {
            int? index = finding.RecordIndexOf(person.Xref);
            var recordPerson = index is int i ? finding.Record!.Persons[i] : null;
            if (OutOfScope(finding, recordPerson))
            {
                entry.Drop.Add(person.Xref);
                entry.Todo(TodoCodes.OutOfScopeParent,
                    $"dropping {person.Xref} {person.Name} ({recordPerson!.Role}): a parent of a subject who bears no study surname, and bears none either; keep them only if they are in scope.");
                continue;
            }

            var result = index is int at ? match.Persons.FirstOrDefault(p => p.Index == at) : null;
            if (result is { Verdict: RecordVerdict.Single, ConfidentMatchXref: { } confident } && taken.Add(confident))
            {
                entry.Bind.Add(new XrefPair(person.Xref, confident));
                entry.Todo(TodoCodes.ConfirmBinding,
                    $"bound {person.Xref} {person.Name} to {confident} (match_record single, score {Score(result.ConfidentMatchScore)}): confirm, or move it.");
            }
            else if (kin.FirstOrDefault(k => IsKinOf(k, index, recordPerson?.Name ?? person.Name) && !taken.Contains(k.TreeXref)) is { } relative)
            {
                taken.Add(relative.TreeXref);
                entry.Bind.Add(new XrefPair(person.Xref, relative.TreeXref));
                entry.Todo(TodoCodes.ConfirmBinding,
                    $"bound {person.Xref} {person.Name} to {relative.TreeXref} {relative.TreeName}, the target's {relative.Relation} in the tree (match_record matchedKin): confirm, or move it.");
            }
            else Unbound(person.Xref, person.Name, index, result, entry);
        }
    }

    bool OutOfScope(CorrelationFinding finding, Match.RecordPersonDescription? person)
    {
        if (study is null || person?.Role is not { } role || !(role.Equals("father", StringComparison.OrdinalIgnoreCase) || role.Equals("mother", StringComparison.OrdinalIgnoreCase)))
            return false;
        var subject = finding.Record!.Persons[finding.SubjectIndex];
        return !study.Bears(subject.Name) && !study.Bears(person.Name);
    }

    static bool IsKinOf(RecordKinMatch kin, int? index, string name) =>
        index is int i && kin.RecordIndex is int matched ? matched == i : NameParts.Same(kin.RecordName, name);

    static void Unbound(string xref, string name, int? index, RecordPersonMatch? result, CorrelationDraftEntry entry)
    {
        if (index is null)
        {
            entry.Todo(TodoCodes.UnlinkedPlaceholder,
                $"settle {xref} {name}: no record person is linked to it (record.persons[].placeholder), so match_record could not judge it; bind it, keep it with the relation that links it, or drop it.");
            return;
        }
        string why = result is null ? "match_record returned nothing for its record person"
            : result.PotentialNewPerson ? $"no tree person matches it (possible duplicates: {(result.PossibleDuplicates.Count == 0 ? "none" : string.Join(", ", result.PossibleDuplicates.Select(d => d.Xref)))})"
            : $"match_record's verdict is {result.Verdict}";
        entry.Todo(TodoCodes.UnboundPlaceholder, $"settle {xref} {name}: {why}; bind it, keep it with the relation that links it, or drop it.");
    }

    public static string Score(double? score) => score is double s ? s.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "?";
}
