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
    [InlineData("@I2@", "recordDeathYear", "1882")]
    [InlineData("@I2@", "aliveAfter", "DEAT 1882")]
    [InlineData("@I1@", "minAge", "1867")]
    [InlineData("@I1@", "estimatedBirth", null)]
    [InlineData("@I10@", "estimatedBirth", "-1837 estimated")]
    [InlineData("@I10@", "recordPerson", "Amos Ashworth")]
    public void TreeValue_IsTheTreeSideOfTheField(string xref, string field, string? expected) =>
        Assert.Equal(expected, RecordContradictions.TreeValue(MatchTestModels.Person(Model, xref), field));

    // R3, R4 and R5 of request G51, on a fixture of their own.
    const string LaterGed = """
        0 @I1@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        1 DEAT
        2 DATE 23 MAR 1788
        0 @I2@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        1 WILL
        2 DATE 1 DEC 1750
        0 @I3@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        1 DEAT
        2 DATE 1716
        0 @I4@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        1 FAMS @F1@
        0 @I5@ INDI
        1 NAME Abigail /Marlow/
        1 SEX F
        1 BIRT
        2 DATE 1719
        1 FAMC @F1@
        0 @I6@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        1 DEAT
        2 DATE 1874
        0 @I7@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        1 DEAT
        2 DATE 1872
        0 @I8@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        1 BIRT
        2 DATE 1718
        0 @I9@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        1 BIRT
        2 DATE 1702
        0 @I10@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        1 BIRT
        2 DATE BET 1700 AND 1705
        0 @I11@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        1 BIRT
        2 DATE 1730
        0 @I12@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        1 FAMS @F2@
        0 @I13@ INDI
        1 NAME Ezra /Marlow/
        1 SEX M
        1 BIRT
        2 DATE 1823
        1 FAMC @F2@
        0 @I14@ INDI
        1 NAME Hannah /Marlow/
        1 SEX F
        1 FAMS @F3@
        0 @I15@ INDI
        1 NAME Jonas /Marlow/
        1 SEX M
        1 BIRT
        2 DATE 1750
        1 FAMS @F3@
        0 @I16@ INDI
        1 NAME Asa /Marlow/
        1 SEX M
        1 BIRT
        2 DATE 1783
        1 FAMC @F3@
        0 @I17@ INDI
        1 NAME Eli /Marlow/
        1 SEX M
        1 BIRT
        2 DATE 1786
        1 FAMC @F3@
        0 @I18@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        1 BIRT
        2 DATE 1700
        1 FAMS @F4@
        0 @I19@ INDI
        1 NAME Seth /Marlow/
        1 SEX M
        1 BIRT
        2 DATE 1823
        1 FAMC @F4@
        0 @I20@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        0 @F1@ FAM
        1 HUSB @I4@
        1 CHIL @I5@
        0 @F2@ FAM
        1 HUSB @I12@
        1 CHIL @I13@
        0 @F3@ FAM
        1 HUSB @I15@
        1 WIFE @I14@
        1 CHIL @I16@
        1 CHIL @I17@
        0 @F4@ FAM
        1 HUSB @I18@
        1 CHIL @I19@
        """;

    static readonly GedModel LaterModel = MatchTestModels.Build(LaterGed);

    static IReadOnlyList<RecordContradiction> CheckLater(string xref, RecordPersonDescription person, string eventDate)
    {
        var record = new RecordDescription { Persons = [person], Event = new RecordEventDescription { Date = eventDate } };
        var kin = StatedKin.Resolve(record, 0);
        var candidate = MatchTestModels.Person(LaterModel, xref);
        return new RecordContradictions(record, 0, kin).For(candidate, Scorer.MatchKin(candidate, kin));
    }

    static RecordPersonDescription Moses(bool? deceased = null, int? deathYear = null, int? minAge = null) =>
        new() { Name = "Moses Marlow", Deceased = deceased, DeathYear = deathYear, MinAge = minAge };

    [Theory]
    [InlineData("@I1@", "DEAT 1788")]
    [InlineData("@I2@", "WILL 1750")]
    public void ADeceasedPersonShownAliveLater_IsContradicted(string xref, string tree) =>
        Assert.Equal([new RecordContradiction("aliveAfter", "1718", tree)], CheckLater(xref, Moses(deceased: true), "26 MAY 1718"));

    [Fact]
    public void ADeceasedPersonWhoDiedBeforeTheRecord_FitsIt() =>
        Assert.Empty(CheckLater("@I3@", Moses(deceased: true), "26 MAY 1718"));

    [Fact]
    public void AChildBornWithinAYearOfTheDeath_IsNoContradiction() =>
        Assert.Empty(CheckLater("@I4@", Moses(deceased: true), "26 MAY 1718"));

    [Fact]
    public void ADeathMoreThanTwoYearsFromTheStatedOne_ContradictsIt_AndNotAliveAfter() =>
        Assert.Equal([new RecordContradiction("recordDeathYear", "1871", "1874")], CheckLater("@I6@", Moses(deathYear: 1871), "1871"));

    [Fact]
    public void ADeathWithinTwoYearsOfTheStatedOne_IsNoContradiction() =>
        Assert.Empty(CheckLater("@I7@", Moses(deathYear: 1871), "1871"));

    [Fact]
    public void ADatedDeathIsComparedWithTheStatedOneAlone_WithItsTolerance() =>
        Assert.Empty(CheckLater("@I6@", Moses(deathYear: 1872), "1872"));

    [Fact]
    public void ARecordThatDoesNotShowItsPersonDead_KeepsTheDeathYearRule() =>
        Assert.Equal([new RecordContradiction("deathYear", "1718", "1716")], CheckLater("@I3@", Moses(), "1718"));

    [Fact]
    public void ACandidateTooYoungForTheStatedMinimumAge_IsContradicted() =>
        Assert.Equal([new RecordContradiction("minAge", "21", "1718")], CheckLater("@I8@", Moses(minAge: 21), "24 APR 1723"));

    [Theory]
    [InlineData("@I9@")]
    [InlineData("@I10@")]
    public void ACandidateOfAgeOnSomeReadingOfTheDates_IsNoContradiction(string xref) =>
        Assert.Empty(CheckLater(xref, Moses(minAge: 21), "24 APR 1723"));

    [Fact]
    public void ACandidateBornAfterTheEvent_ReportsEventYearAndNotMinAge() =>
        Assert.Equal([new RecordContradiction("eventYear", "1723", "1730")], CheckLater("@I11@", Moses(minAge: 21), "24 APR 1723"));

    [Fact]
    public void AChildBornLongAfterTheEvent_PlacesAnUndatedBirthAfterIt() =>
        Assert.Equal([new RecordContradiction("estimatedBirth", "1738", "1753-1810 estimated")], CheckLater("@I12@", Moses(), "31 MAY 1738"));

    [Fact]
    public void ASpouseAndChildren_NarrowTheEstimate() =>
        Assert.Equal([new RecordContradiction("estimatedBirth", "1682", "1716-1770 estimated")], CheckLater("@I14@", Moses(), "1682"));

    [Fact]
    public void AnEstimateThatDoesNotBeginAfterTheEvent_IsNoContradiction() =>
        Assert.Empty(CheckLater("@I12@", Moses(), "1790"));

    [Fact]
    public void ADatedBirth_IsNeverEstimated() =>
        Assert.Empty(CheckLater("@I18@", Moses(), "1738"));

    [Fact]
    public void NoFamilyDate_GivesNoEstimate() =>
        Assert.Empty(CheckLater("@I20@", Moses(), "1738"));

    [Theory]
    [InlineData("@I11@", "1696", 34)]
    [InlineData("@I3@", "1736", 20)]
    [InlineData("@I8@", "BEF 1900", null)]
    public void YearsFromEvent_MeasuresADeathYearOrEventYearEntry(string xref, string eventDate, int? expected)
    {
        var record = new RecordDescription { Persons = [Moses()], Event = new RecordEventDescription { Date = eventDate } };
        var contradictions = new RecordContradictions(record, 0, StatedKin.Resolve(record, 0));
        var candidate = MatchTestModels.Person(LaterModel, xref);

        Assert.Equal(expected, contradictions.YearsFromEvent(candidate, contradictions.For(candidate, [])));
    }

    [Fact]
    public void YearsFromEvent_IsNullForAnyOtherEntry()
    {
        var record = new RecordDescription { Persons = [Moses() with { IsMale = false }], Event = new RecordEventDescription { Date = "1720" } };
        var contradictions = new RecordContradictions(record, 0, StatedKin.Resolve(record, 0));
        var candidate = MatchTestModels.Person(LaterModel, "@I8@");

        Assert.Null(contradictions.YearsFromEvent(candidate, contradictions.For(candidate, [])));
    }

    [Fact]
    public void With_PutsAnAddedEntryInFieldOrder() =>
        Assert.Equal(
            ["sex", "recordPerson", "estimatedBirth"],
            RecordContradictions.With(
                [new RecordContradiction("sex", "F", "M"), new RecordContradiction("estimatedBirth", "1700", "1750-1800 estimated")],
                new RecordContradiction("recordPerson", "Ezra Marlow (son)", "Ezra Marlow")).Select(c => c.Field));
}
