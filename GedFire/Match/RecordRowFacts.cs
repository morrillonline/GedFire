using GedFire.Gen;

namespace GedFire.Match;

/// <summary>What match_record reports beside the score for each tree person it shows for one record person.</summary>
public sealed class RecordRowFacts
{
    readonly RecordContradictions _contradictions;
    readonly Func<GedIndividual, IReadOnlyList<RecordKinMatch>> _matchedKin;
    readonly GivenNameAgreement _givenNames;
    readonly string _recordName;
    readonly KinOfMatch? _kinOfMatch;

    /// <param name="matchedKin">The stated kin found among a tree person's own relatives.</param>
    /// <param name="chosen">The tree person the record person is bound or confidently matched to; null when none.</param>
    public RecordRowFacts(
        RecordDescription record, int personIndex, Func<GedIndividual, IReadOnlyList<RecordKinMatch>> matchedKin,
        GivenNameAgreement givenNames, GedIndividual? chosen)
    {
        _contradictions = new RecordContradictions(record, personIndex, StatedKin.Resolve(record, personIndex));
        _matchedKin = matchedKin;
        _givenNames = givenNames;
        _recordName = record.Persons[personIndex].Name;
        _kinOfMatch = chosen is null ? null : new KinOfMatch(chosen);
    }

    public IReadOnlyList<RecordContradiction> Contradictions(GedIndividual person) => _contradictions.For(person, _matchedKin(person));

    /// <summary>"same" or "near": see <see cref="GivenNameAgreement"/>.</summary>
    public string GivenName(GedIndividual person) => _givenNames.Of(_recordName, person);

    public string? KinOfMatch(GedIndividual person) => _kinOfMatch?.Of(person);

    public int? YearsFromEvent(GedIndividual person, IReadOnlyList<RecordContradiction> contradictions) =>
        _contradictions.YearsFromEvent(person, contradictions);
}
