using GedCore;
using GedCore.Import;
using GedCore.Matching;
using GedFire.Gen;
using GedFire.Match;

namespace GedFire.Import;

// ---------------------------------------------------------------------------
// Correlates each person of an imported tree with the master's people, with
// match_record's machinery. Each person is matched as a small record: the
// person with their parents, spouses and children, every relative already
// matched bound to that master person, so anchors carry a family across. Passes
// repeat until one matches nobody new. A master person two source people both
// claim is matched to neither.
// ---------------------------------------------------------------------------

public sealed class PersonCorrelator
{
    // A sole same-name candidate with no fact to agree or disagree with is the person only when the names all but match.
    const double NameOnlyFloor = 95.0;
    const int CandidatesListed = 5;

    // The contradictions that make a confident match a different person: a mismatched place is a conflict to report.
    static readonly HashSet<string> Contradicting = new(StringComparer.Ordinal)
        { "sex", "birthYear", "deathYear", "recordDeathYear", "parent" };

    readonly RecordMatcher _matcher;

    public PersonCorrelator(NicknameDirectory nicknames) => _matcher = new RecordMatcher(nicknames);

    sealed record Judgement(string Signature, string? Match, PersonDecision Unmatched);

    public IReadOnlyDictionary<string, PersonDecision> Correlate(
        GedDocument master, GedDocument source, CancellationToken cancellationToken = default)
    {
        var index = new MatchIndex(ModelBuilder.Build(master));
        var tree = ModelBuilder.Build(source);
        var people = source.Records.Where(r => r.Tag == "INDI" && r.Xref is not null)
            .Select(r => tree.Individuals[r.Xref!]).ToList();

        var matched = new Dictionary<string, string>(StringComparer.Ordinal);
        var claimed = new Dictionary<string, string>(StringComparer.Ordinal);
        var judged = new Dictionary<string, Judgement>(StringComparer.Ordinal);
        var contested = new Dictionary<string, string>(StringComparer.Ordinal);

        while (true)
        {
            contested.Clear();
            var proposals = new List<(string Source, string Master)>();
            foreach (var person in people.Where(p => !matched.ContainsKey(p.Xref)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var record = Describe(person, matched, out string signature);
                if (!judged.TryGetValue(person.Xref, out var judgement) || judgement.Signature != signature)
                    judged[person.Xref] = judgement = Judge(index, record, signature);
                if (judgement.Match is { } match) proposals.Add((person.Xref, match));
            }

            var accepted = new List<(string Source, string Master)>();
            foreach (var group in proposals.GroupBy(p => p.Master, StringComparer.Ordinal))
            {
                var sources = group.Select(p => p.Source).ToList();
                if (sources.Count == 1 && !claimed.ContainsKey(group.Key))
                {
                    accepted.Add(group.Single());
                    continue;
                }
                foreach (string person in sources)
                    contested[person] = $"{group.Key} is also the match of {claimed.GetValueOrDefault(group.Key) ?? sources.First(s => s != person)}";
            }
            if (accepted.Count == 0) break;
            foreach (var (person, masterXref) in accepted)
            {
                matched[person] = masterXref;
                claimed[masterXref] = person;
            }
        }

        return people.ToDictionary(p => p.Xref, p =>
            matched.TryGetValue(p.Xref, out var xref) ? PersonDecision.Matched(xref)
            : contested.TryGetValue(p.Xref, out var why) ? PersonDecision.Ambiguous(why, [])
            : judged[p.Xref].Unmatched, StringComparer.Ordinal);
    }

    // The person as a record of their immediate family; the signature changes whenever a relative's binding does.
    static RecordDescription Describe(GedIndividual person, Dictionary<string, string> matched, out string signature)
    {
        var persons = new List<RecordPersonDescription> { Person(person, null) };
        var relationships = new List<RecordRelationship>();
        void Add(IEnumerable<GedIndividual> kin, RecordRelationshipKind kind)
        {
            foreach (var relative in kin)
            {
                relationships.Add(new RecordRelationship(kind, 0, persons.Count));
                persons.Add(Person(relative, matched.GetValueOrDefault(relative.Xref)));
            }
        }
        Add(TreeKin.Parents(person), RecordRelationshipKind.ChildOf);
        Add(TreeKin.Spouses(person), RecordRelationshipKind.SpouseOf);
        Add(TreeKin.Children(person), RecordRelationshipKind.ParentOf);
        signature = string.Join('|', persons.Skip(1).Select(p => p.Xref));
        return new RecordDescription { Persons = persons, Relationships = relationships, Focus = 0 };
    }

    static RecordPersonDescription Person(GedIndividual individual, string? xref) => new()
    {
        Name = PersonDisplay.FullName(individual),
        IsMale = individual.SexRecorded ? individual.IsMale : null,
        BirthYear = Year(individual.Birth),
        BirthPlace = individual.Birth?.Place is { Length: > 0 } place ? place : null,
        DeathYear = Year(individual.Death),
        Deceased = individual.DeathOrBurial is not null ? true : null,
        Xref = xref,
    };

    static int? Year(GedEvent? gedEvent) => GedDate.ParseYear(gedEvent?.Date) is > 0 and var year ? year : null;

    Judgement Judge(MatchIndex index, RecordDescription record, string signature)
    {
        var result = _matcher.Match(index, record).Persons[0];
        var rows = result.Candidates;
        List<ImportCandidate> candidates = [.. rows.Take(CandidatesListed).Select(c => new ImportCandidate(c.Xref, c.Name, c.Score))];

        switch (result.Verdict)
        {
            case RecordVerdict.Single:
                var chosen = rows.First(c => c.Xref == result.ConfidentMatchXref);
                return chosen.Contradictions.FirstOrDefault(c => Contradicting.Contains(c.Field)) is { } contradiction
                    ? new(signature, null, PersonDecision.Ambiguous(
                        $"{chosen.Xref} ({chosen.Name}) contradicts the source: {contradiction.Field} is {contradiction.Record} in the source and {contradiction.Tree} in the master",
                        candidates))
                    : new(signature, chosen.Xref, PersonDecision.Matched(chosen.Xref));
            case RecordVerdict.Weak when rows.Count == 1 && rows[0].Subscores.Name >= NameOnlyFloor
                                         && rows[0].Contradictions.All(c => c.Field == "birthPlace"):
                return new(signature, rows[0].Xref, PersonDecision.Matched(rows[0].Xref));
            case RecordVerdict.Weak:
                return new(signature, null, PersonDecision.Ambiguous(
                    $"only the name ties this person to {rows[0].Xref} ({rows[0].Name})", candidates));
            case RecordVerdict.Candidates:
                return new(signature, null, PersonDecision.Ambiguous($"{rows.Count} master people are plausible matches", candidates));
            default:
                return new(signature, null, PersonDecision.NewPerson);
        }
    }
}
