using GedCore.Matching;
using GedFire.Gen;
using GedFire.Match;

namespace GedCore.Tests;

public class RecordContradictionsTests
{
    const string Ged = """
        0 @I1@ INDI
        1 NAME John /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE 1867
        0 @I2@ INDI
        1 NAME John /Ashworth/
        1 SEX M
        1 DEAT
        2 DATE 1882
        0 @I3@ INDI
        1 NAME John /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE 1849
        0 @I4@ INDI
        1 NAME John /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE ABT 1850
        0 @I5@ INDI
        1 NAME John /Ashworth/
        1 SEX M
        1 FAMS @F1@
        0 @I6@ INDI
        1 NAME Frankie M. /Farrington/
        1 SEX F
        1 FAMS @F1@
        0 @I7@ INDI
        1 NAME John /Ashworth/
        1 SEX M
        1 FAMS @F2@
        0 @I8@ INDI
        1 NAME Hattie M. /Hussey/
        1 SEX F
        1 FAMS @F2@
        0 @I9@ INDI
        1 NAME John /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE BEF 1850
        2 PLAC Belmont, Waldo, Maine
        1 FAMC @F3@
        0 @I10@ INDI
        1 NAME Amos /Ashworth/
        1 SEX M
        1 FAMS @F3@
        0 @I11@ INDI
        1 NAME Ruth /Holt/
        1 SEX F
        1 FAMS @F3@
        0 @I12@ INDI
        1 NAME John /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE 1890
        0 @F1@ FAM
        1 HUSB @I5@
        1 WIFE @I6@
        0 @F2@ FAM
        1 HUSB @I7@
        1 WIFE @I8@
        0 @F3@ FAM
        1 HUSB @I10@
        1 WIFE @I11@
        1 CHIL @I9@
        """;

    static readonly GedModel Model = MatchTestModels.Build(Ged);
    static readonly RecordCandidateScorer Scorer = new(NicknameDirectory.LoadEmbedded());

    static RecordDescription Record(RecordPersonDescription person, string? eventDate = "1885", params RecordPersonDescription[] kin) => new()
    {
        Persons = [person, .. kin],
        Relationships = [.. kin.Select((_, i) => new RecordRelationship(RecordRelationshipKind.SpouseOf, 0, i + 1))],
        Event = eventDate is null ? null : new RecordEventDescription { Date = eventDate },
    };

    static RecordPersonDescription John(int? birthYear = null, int? age = null, bool? isMale = null, string? birthPlace = null) =>
        new() { Name = "John Ashworth", BirthYear = birthYear, Age = age, IsMale = isMale, BirthPlace = birthPlace };

    static IReadOnlyList<RecordContradiction> Check(string xref, RecordDescription record)
    {
        var kin = StatedKin.Resolve(record, 0);
        var candidate = MatchTestModels.Person(Model, xref);
        return new RecordContradictions(record, 0, kin).For(candidate, Scorer.MatchKin(candidate, kin));
    }

    [Fact]
    public void ABirthYearFromAStatedAge_ContradictsABirthMoreThanTwoYearsAway() =>
        Assert.Equal([new RecordContradiction("birthYear", "1851", "1867")], Check("@I1@", Record(John(age: 34))));

    [Fact]
    public void ADeathBeforeTheEvent_ContradictsIt() =>
        Assert.Equal([new RecordContradiction("deathYear", "1885", "1882")], Check("@I2@", Record(John())));

    [Fact]
    public void ABirthTwoYearsAway_IsNoContradiction() =>
        Assert.Empty(Check("@I3@", Record(John(birthYear: 1851))));

    [Fact]
    public void ABirthPlaceTheTreeDoesNotHold_IsNotCompared() =>
        Assert.Empty(Check("@I4@", Record(John(birthPlace: "Vermont"))));

    [Theory]
    [InlineData(1852, null)]
    [InlineData(1853, "1853")]
    public void ABeforeDate_EndsInItsOwnYear(int birthYear, string? contradicted) =>
        Assert.Equal(
            contradicted is null ? [] : [new RecordContradiction("birthYear", contradicted, "-1850")],
            Check("@I9@", Record(John(birthYear: birthYear), eventDate: null)));

    [Fact]
    public void ARecordedSpouseWhoseNameDoesNotAgree_ContradictsTheStatedSpouse() =>
        Assert.Equal(
            [new RecordContradiction("spouse", "Hattie M Morrill", "Frankie M. Farrington")],
            Check("@I5@", Record(John(), "1885", new RecordPersonDescription { Name = "Hattie M Morrill" })));

    [Fact]
    public void AWifeRecordedUnderHerMarriedSurname_IsNoContradiction() =>
        Assert.Empty(Check("@I7@", Record(John(), "1885", new RecordPersonDescription { Name = "Hattie M Morrill" })));

    [Fact]
    public void RecordedParentsNoneOfWhomAgree_ContradictTheStatedParent()
    {
        var record = new RecordDescription
        {
            Persons = [John(), new RecordPersonDescription { Name = "Silas Ashworth" }],
            Relationships = [new RecordRelationship(RecordRelationshipKind.ChildOf, 0, 1)],
        };

        Assert.Equal([new RecordContradiction("parent", "Silas Ashworth", "Amos Ashworth; Ruth Holt")], Check("@I9@", record));
    }

    [Fact]
    public void ABirthPlaceNeitherContainingTheOther_ContradictsIt_AndOneThatContainsItDoesNot()
    {
        Assert.Equal([new RecordContradiction("birthPlace", "Vermont", "Belmont, Waldo, Maine")], Check("@I9@", Record(John(birthPlace: "Vermont"), eventDate: null)));
        Assert.Empty(Check("@I9@", Record(John(birthPlace: "Maine"), eventDate: null)));
    }

    [Fact]
    public void ABirthAfterTheEvent_ContradictsTheEventYear() =>
        Assert.Equal([new RecordContradiction("eventYear", "1885", "1890")], Check("@I12@", Record(John())));

    [Fact]
    public void EntriesFollowTheFieldOrder() =>
        Assert.Equal(["sex", "birthYear"], Check("@I1@", Record(John(age: 34, isMale: false))).Select(c => c.Field));

    [Fact]
    public void TheSexEntry_GivesBothSides() =>
        Assert.Equal(new RecordContradiction("sex", "F", "M"), Check("@I1@", Record(John(isMale: false)))[0]);

    [Theory]
    [InlineData("@I9@", "birthYear", "-1850")]
    [InlineData("@I9@", "birthPlace", "Belmont, Waldo, Maine")]
    [InlineData("@I9@", "parent", "Amos Ashworth; Ruth Holt")]
    [InlineData("@I2@", "deathYear", "1882")]
    [InlineData("@I2@", "birthYear", null)]
    [InlineData("@I2@", "height", null)]
    public void TreeValue_IsTheTreeSideOfTheField(string xref, string field, string? expected) =>
        Assert.Equal(expected, RecordContradictions.TreeValue(MatchTestModels.Person(Model, xref), field));
}
