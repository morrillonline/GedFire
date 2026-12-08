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
    public static IReadOnlyList<string> Fields => FieldOrder;

    static readonly string[] FieldOrder =
    [
        "sex", "birthYear", "deathYear", "eventYear", "birthPlace", "spouse", "parent",
        RecordPersonContradiction.Field, "recordDeathYear", "aliveAfter", "minAge", "estimatedBirth",
    ];

    // A birth or death year further than this from the record's is another person, matching where the lifespan subscore reaches 0.
    const int BirthYearTolerance = 2;
    // A child born within a year of the record person's death may be his.
    const int AliveAfterTolerance = 1;

    readonly RecordPersonDescription _person;
    readonly StatedKin _kin;
    readonly YearRange? _event;
    readonly YearRange? _recordBirth;
    readonly YearRange? _deathBound;

    public RecordContradictions(RecordDescription record, int personIndex, StatedKin kin)
    {
        _person = record.Persons[personIndex];
        _kin = kin;
        _event = YearRange.Of(record.Event?.Date);
        _recordBirth = RecordBirth(_person, _event);
        _deathBound = DeathBound(_person, _event);
    }

    /// <summary>The contradictions of <paramref name="candidate"/>, whose own matched kin are <paramref name="matchedKin"/>.</summary>
    public IReadOnlyList<RecordContradiction> For(GedIndividual candidate, IReadOnlyList<RecordKinMatch> matchedKin)
    {
        var found = new List<RecordContradiction>();
        bool Add(string field, string? record)
        {
            if (record is null) return false;
            found.Add(new(field, record, TreeValue(candidate, field)!));
            return true;
        }

        Add("sex", Sex(candidate));
        Add("birthYear", BirthYear(candidate));
        Add("deathYear", DeathYear(candidate));
        bool eventYear = Add("eventYear", EventYear(candidate));
        Add("birthPlace", BirthPlace(candidate));
        Add("spouse", Unmatched(_kin.Spouses, TreeKin.Spouses(candidate), "spouse", matchedKin));
        Add("parent", Unmatched(_kin.Parents, TreeKin.Parents(candidate), "parent", matchedKin));
        if (!Add("recordDeathYear", RecordDeathYear(candidate))) Add("aliveAfter", AliveAfter(candidate));
        if (!eventYear) Add("minAge", MinAge(candidate));
        Add("estimatedBirth", EstimatedBirth(candidate));
        return found;
    }

    /// <summary>
    /// The years between the event and the tree date of a deathYear or eventYear entry in <paramref name="contradictions"/>,
    /// the smaller when both are present; null when neither is, or an end that would measure it is open.
    /// </summary>
    public int? YearsFromEvent(GedIndividual candidate, IReadOnlyList<RecordContradiction> contradictions)
    {
        if (_event is not { } ev) return null;
        int? death = contradictions.Any(c => c.Field == "deathYear") ? Between(YearRange.Of(candidate.DeathOrBurial?.Date), ev) : null;
        int? birth = contradictions.Any(c => c.Field == "eventYear") ? Between(YearRange.Of(candidate.Birth?.Date), ev) : null;
        return death is int d && birth is int b ? Math.Min(d, b) : death ?? birth;
    }

    // The earliest year of the later range less the latest year of the earlier one.
    static int? Between(YearRange? tree, YearRange ev)
    {
        if (tree is null) return null;
        bool treeLater = tree.Earliest > ev.Latest;
        var (later, earlier) = treeLater ? (tree, ev) : (ev, tree);
        return later.Earliest - earlier.Latest;
    }

    /// <summary>The tree's side of a contradiction on <paramref name="field"/>, as <see cref="For"/> writes it; null when the tree holds no value or the field is unknown.</summary>
    public static string? TreeValue(GedIndividual person, string field) => field switch
    {
        "sex" => person.SexRecorded ? (person.IsMale ? "M" : "F") : null,
        "birthYear" or "eventYear" or "minAge" => YearRange.Of(person.Birth?.Date)?.Text,
        "deathYear" or "recordDeathYear" => YearRange.Of(person.DeathOrBurial?.Date)?.Text,
        "birthPlace" => person.Birth?.Place is { Length: > 0 } place ? place : null,
        "spouse" => Names(TreeKin.Spouses(person)),
        "parent" => Names(TreeKin.Parents(person)),
        RecordPersonContradiction.Field => PersonDisplay.FullName(person),
        "aliveAfter" => LatestLifeFact.Of(person)?.Text,
        "estimatedBirth" => BirthEstimate.Of(person) is { } estimate ? $"{estimate.Text} estimated" : null,
        _ => null,
    };

    /// <summary><paramref name="contradictions"/> with <paramref name="added"/>, every entry in field order.</summary>
    public static IReadOnlyList<RecordContradiction> With(IReadOnlyList<RecordContradiction> contradictions, RecordContradiction added) =>
        [.. contradictions.Append(added).OrderBy(c => Array.IndexOf(FieldOrder, c.Field))];

    static string? Names(List<GedIndividual> people) => people.Count == 0 ? null : string.Join("; ", people.Select(PersonDisplay.FullName));

    // A stated age gives a birth range as wide as the event's; a stated birth year gives that year.
    static YearRange? RecordBirth(RecordPersonDescription person, YearRange? recordEvent) =>
        person.Age is int age && recordEvent is { } ev
            ? new YearRange(ev.Earliest - age, ev.Latest - age)
            : person.BirthYear is int year ? new YearRange(year, year) : null;

    // The years the record person died in: the stated year, else by the event's end.
    static YearRange? DeathBound(RecordPersonDescription person, YearRange? recordEvent) =>
        person.DeathYear is int year ? new YearRange(year, year)
        : person.Deceased == true && recordEvent?.Latest is int latest ? new YearRange(null, latest)
        : null;

    string? Sex(GedIndividual candidate) =>
        _person.IsMale is bool stated && candidate.SexRecorded && candidate.IsMale != stated ? (stated ? "M" : "F") : null;

    string? BirthYear(GedIndividual candidate) =>
        _recordBirth is { } record && YearRange.Of(candidate.Birth?.Date) is { } tree && record.Apart(tree) > BirthYearTolerance
            ? record.Text
            : null;

    // A record of a dead person, such as his estate inventory, fits a death before its date.
    string? DeathYear(GedIndividual candidate) =>
        !_person.IsDeceased && _event is { Earliest: { } begins } ev
        && YearRange.Of(candidate.DeathOrBurial?.Date) is { Latest: { } died } && died < begins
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

    string? RecordDeathYear(GedIndividual candidate) =>
        _person.DeathYear is int stated && YearRange.Of(candidate.DeathOrBurial?.Date) is { } tree
        && new YearRange(stated, stated).Apart(tree) > BirthYearTolerance
            ? $"{stated}"
            : null;

    // A death the record dates is compared by recordDeathYear alone, with its tolerance.
    string? AliveAfter(GedIndividual candidate) =>
        _deathBound is { Latest: { } died }
        && !(_person.DeathYear is not null && YearRange.Of(candidate.DeathOrBurial?.Date) is not null)
        && LatestLifeFact.Of(candidate) is { Range.Earliest: { } begins } && begins - died > AliveAfterTolerance
            ? $"{died}"
            : null;

    // Too young on every reading of the dates: the latest the event can be, less the earliest he can be born.
    string? MinAge(GedIndividual candidate) =>
        _person.MinAge is int minAge && _event is { Latest: { } ends }
        && YearRange.Of(candidate.Birth?.Date) is { Earliest: { } born } && ends - born < minAge
            ? $"{minAge}"
            : null;

    string? EstimatedBirth(GedIndividual candidate)
    {
        if (_event is not { } ev || BirthEstimate.Of(candidate) is not { } estimate) return null;
        bool bornAfter = estimate.Earliest > ev.Latest;
        bool tooOld = ev.Earliest - estimate.Latest > RecordCandidateScorer.MaxAgeAtEvent;
        return bornAfter || tooOld ? ev.Text : null;
    }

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
