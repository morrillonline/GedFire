namespace GedFire.Match;

/// <summary>
/// The recordPerson contradiction: the tree person is already the chosen match of another person the same record
/// names, as a will names its maker and his son of the same name.
/// </summary>
public sealed class RecordPersonContradiction(RecordDescription record, Func<int, string?> chosenXref)
{
    public const string Field = "recordPerson";

    /// <summary><paramref name="person"/> with the contradiction added to each candidate and survey row it applies to.</summary>
    public RecordPersonMatch AddTo(RecordPersonMatch person) => person with
    {
        Candidates = [.. person.Candidates.Select(c => c with { Contradictions = With(person.Index, c.Xref, c.Name, c.Contradictions) })],
        SameNameSurvey = [.. person.SameNameSurvey.Select(s => s with { Contradictions = With(person.Index, s.Xref, s.Name, s.Contradictions) })],
    };

    IReadOnlyList<RecordContradiction> With(int personIndex, string xref, string displayName, IReadOnlyList<RecordContradiction> contradictions) =>
        For(personIndex, xref, displayName) is { } found ? RecordContradictions.With(contradictions, found) : contradictions;

    // The first other entry, in the record's order, whose chosen xref is this one.
    RecordContradiction? For(int personIndex, string xref, string displayName)
    {
        for (int i = 0; i < record.Persons.Count; i++)
        {
            if (i == personIndex || chosenXref(i) != xref) continue;
            var other = record.Persons[i];
            return new(Field, other.Role is { } role ? $"{other.Name} ({role})" : other.Name, displayName);
        }
        return null;
    }
}
