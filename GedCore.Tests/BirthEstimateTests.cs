using GedFire.Match;

namespace GedCore.Tests;

public class BirthEstimateTests
{
    const string Ged = """
        0 @I1@ INDI
        1 NAME Moses /Marlow/
        1 FAMC @F1@
        1 DEAT
        2 DATE BEF 1790
        0 @I2@ INDI
        1 NAME Amos /Marlow/
        1 BIRT
        2 DATE 1700
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Seth /Marlow/
        1 FAMS @F2@
        0 @I4@ INDI
        1 NAME Asa /Marlow/
        1 BIRT
        2 DATE 1700
        1 FAMC @F2@
        0 @I5@ INDI
        1 NAME Eli /Marlow/
        1 BIRT
        2 DATE 1800
        1 FAMC @F2@
        0 @I6@ INDI
        1 NAME Jonas /Marlow/
        1 FAMS @F3@
        1 FAMS @F4@
        0 @F1@ FAM
        1 HUSB @I2@
        1 CHIL @I1@
        0 @F2@ FAM
        1 HUSB @I3@
        1 CHIL @I4@
        1 CHIL @I5@
        0 @F3@ FAM
        1 HUSB @I6@
        1 MARR
        2 DATE 1760
        0 @F4@ FAM
        1 HUSB @I6@
        1 MARR
        2 DATE 1740
        """;

    static readonly GedFire.Gen.GedModel Model = MatchTestModels.Build(Ged);

    static string? Of(string xref) => BirthEstimate.Of(MatchTestModels.Person(Model, xref))?.Text;

    [Fact]
    public void AParentsBirthAndAnOpenDeath_ShareTheYearsBothAllow() =>
        Assert.Equal("1713-1770", Of("@I1@"));

    [Fact]
    public void ChildrenTooFarApartForOneParent_GiveNoEstimate() =>
        Assert.Null(Of("@I3@"));

    [Fact]
    public void OnlyTheEarliestMarriage_Counts() =>
        Assert.Equal("1670-1727", Of("@I6@"));
}
