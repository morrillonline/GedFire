using GedCore;
using GedCore.Matching;
using GedFire.Gen;

namespace GedFire.Match;

/// <summary>One fact a tree candidate holds that conflicts with what the record states, each side as text.</summary>
public sealed record RecordContradiction(string Field, string Record, string Tree);

/// <summary>
/// The facts of a tree candidate that conflict with what one record person states. A field is compared only when the
/// record and the tree both hold it; nothing is judged beyond the comparison, so the caller decides what a conflict means.
/// </summary>
public sealed class RecordContradictions
{
    /// <summary>Every field reported, in the order it is reported.</summary>
    public static readonly IReadOnlyList<string> Fields = ["sex", "birthYear", "deathYear", "eventYear", "birthPlace", "spouse", "parent"];

    // A birth year further than this from the record's is another person, matching where the lifespan subscore reaches 0.
    const int BirthYearTolerance = 2;

    readonly RecordPersonDescription _person;
    readonly StatedKin _kin;
    readonly YearRange? _event;
    readonly YearRange? _recordBirth;

    public RecordContradictions(RecordDescription record, int personIndex, StatedKin kin)
    {
        _person = record.Persons[personIndex];
        _kin = kin;
        _event = YearRange.Of(record.Event?.Date);
        _recordBirth = RecordBirth(_person, _event);
    }

    /// <summary>The contradictions of <paramref name="candidate"/>, whose own matched kin are <paramref name="matchedKin"/>.</summary>
    public IReadOnlyList<RecordContradiction> For(GedIndividual candidate, IReadOnlyList<RecordKinMatch> matchedKin)
    {
        var found = new List<RecordContradiction>();
        void Add(string field, string? record) { if (record is not null) found.Add(new(field, record, TreeValue(candidate, field)!)); }

        Add("sex", Sex(candidate));
        Add("birthYear", BirthYear(candidate));
        Add("deathYear", DeathYear(candidate));
        Add("eventYear", EventYear(candidate));
        Add("birthPlace", BirthPlace(candidate));
        Add("spouse", Unmatched(_kin.Spouses, TreeKin.Spouses(candidate), "spouse", matchedKin));
        Add("parent", Unmatched(_kin.Parents, TreeKin.Parents(candidate), "parent", matchedKin));
        return found;
    }

    /// <summary>The tree's side of a contradiction on <paramref name="field"/>, as <see cref="For"/> writes it; null when the tree holds no value or the field is unknown.</summary>
    public static string? TreeValue(GedIndividual person, string field) => field switch
    {
        "sex" => person.SexRecorded ? (person.IsMale ? "M" : "F") : null,
        "birthYear" or "eventYear" => YearRange.Of(person.Birth?.Date)?.Text,
        "deathYear" => YearRange.Of(person.DeathOrBurial?.Date)?.Text,
        "birthPlace" => person.Birth?.Place is { Length: > 0 } place ? place : null,
        "spouse" => Names(TreeKin.Spouses(person)),
        "parent" => Names(TreeKin.Parents(person)),
        _ => null,
    };

    static string? Names(List<GedIndividual> people) => people.Count == 0 ? null : string.Join("; ", people.Select(PersonDisplay.FullName));

    // A stated age gives a birth range as wide as the event's; a stated birth year gives that year.
    static YearRange? RecordBirth(RecordPersonDescription person, YearRange? recordEvent) =>
        person.Age is int age && recordEvent is { } ev
            ? new YearRange(ev.Earliest - age, ev.Latest - age)
            : person.BirthYear is int year ? new YearRange(year, year) : null;

    string? Sex(GedIndividual candidate) =>
        _person.IsMale is bool stated && candidate.SexRecorded && candidate.IsMale != stated ? (stated ? "M" : "F") : null;

    string? BirthYear(GedIndividual candidate) =>
        _recordBirth is { } record && YearRange.Of(candidate.Birth?.Date) is { } tree && record.Apart(tree) > BirthYearTolerance
            ? record.Text
            : null;

    string? DeathYear(GedIndividual candidate) =>
        _event is { Earliest: { } begins } ev && YearRange.Of(candidate.DeathOrBurial?.Date) is { Latest: { } died } && died < begins
            ? ev.Text
            : null;

    string? EventYear(GedIndividual candidate)
    {
        if (_event is not { } ev || YearRange.Of(candidate.Birth?.Date) is not { Earliest: { } born }) return null;
        bool bornAfter = ev.Latest is int ends && born > ends;
        bool tooOld = ev.Latest is int last && last - born > RecordCandidateScorer.MaxAgeAtEvent;
        return bornAfter || tooOld ? ev.Text : null;
    }

    string? BirthPlace(GedIndividual candidate) =>
        _person.BirthPlace is { Length: > 0 } record && candidate.Birth?.Place is { Length: > 0 } tree
        && !PlaceNormalizer.Supersedes(record, tree) && !PlaceNormalizer.Supersedes(tree, record)
            ? record
            : null;

    // The first stated kin, in the record's order, that none of the candidate's recorded kin of that relation agrees with.
    string? Unmatched(IReadOnlyList<RecordPersonDescription> stated, List<GedIndividual> tree, string relation, IReadOnlyList<RecordKinMatch> matchedKin)
    {
        if (tree.Count == 0) return null;
        return stated.FirstOrDefault(kin => !matchedKin.Any(m => m.Relation == relation && m.RecordIndex == _kin.IndexOf(kin)))?.Name;
    }
}

/// <summary>The earliest and latest year a GEDCOM date allows; either end is null when the date leaves it open.</summary>
public sealed record YearRange(int? Earliest, int? Latest)
{
    /// <summary>The range of <paramref name="date"/>; null when it names no year.</summary>
    public static YearRange? Of(string? date)
    {
        int? earliest = DateRange.EarliestYear(date), latest = DateRange.LatestYear(date);
        return earliest is null && latest is null ? null : new YearRange(earliest, latest);
    }

    /// <summary>"1850" for one year, "1849-1851" for a span; an open end is left empty, as "-1850" or "1850-".</summary>
    public string Text => Earliest == Latest ? $"{Earliest}" : $"{Earliest}-{Latest}";

    /// <summary>How many years separate the two ranges; 0 when they overlap or an end that would separate them is open.</summary>
    public int Apart(YearRange other) => Math.Max(Math.Max(Gap(Earliest, other.Latest), Gap(other.Earliest, Latest)), 0);

    static int Gap(int? later, int? earlier) => later is int a && earlier is int b ? a - b : 0;
}
