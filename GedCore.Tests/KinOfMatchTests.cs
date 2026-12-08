using GedFire.Match;

namespace GedCore.Tests;

public class KinOfMatchTests
{
    // @I1@ is the chosen person. His father @I2@ and mother @I3@; his son @I4@ and grandson @I5@; his brother @I6@
    // and nephew @I7@; his grandfather @I8@, uncle @I9@ and first cousin @I10@. @I11@ is unrelated, and @I12@ the
    // mother of his son, two links away by another shape.
    const string Ged = """
        0 @I1@ INDI
        1 NAME Ezra /Marlow/
        1 FAMC @F1@
        1 FAMS @F2@
        0 @I2@ INDI
        1 NAME Amos /Marlow/
        1 FAMC @F4@
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Ruth /Holt/
        1 FAMS @F1@
        0 @I4@ INDI
        1 NAME Ezra /Marlow/
        1 FAMC @F2@
        1 FAMS @F3@
        0 @I5@ INDI
        1 NAME Ezra /Marlow/
        1 FAMC @F3@
        0 @I6@ INDI
        1 NAME Seth /Marlow/
        1 FAMC @F1@
        1 FAMS @F5@
        0 @I7@ INDI
        1 NAME Ezra /Marlow/
        1 FAMC @F5@
        0 @I8@ INDI
        1 NAME Ezra /Marlow/
        1 FAMS @F4@
        0 @I9@ INDI
        1 NAME Ezra /Marlow/
        1 FAMC @F4@
        1 FAMS @F6@
        0 @I10@ INDI
        1 NAME Ezra /Marlow/
        1 FAMC @F6@
        0 @I11@ INDI
        1 NAME Ezra /Marlow/
        0 @I12@ INDI
        1 NAME Anna /Pike/
        1 FAMS @F2@
        0 @F1@ FAM
        1 HUSB @I2@
        1 WIFE @I3@
        1 CHIL @I1@
        1 CHIL @I6@
        0 @F2@ FAM
        1 HUSB @I1@
        1 WIFE @I12@
        1 CHIL @I4@
        0 @F3@ FAM
        1 HUSB @I4@
        1 CHIL @I5@
        0 @F4@ FAM
        1 HUSB @I8@
        1 CHIL @I2@
        1 CHIL @I9@
        0 @F5@ FAM
        1 HUSB @I6@
        1 CHIL @I7@
        0 @F6@ FAM
        1 HUSB @I9@
        1 CHIL @I10@
        """;

    static readonly GedFire.Gen.GedModel Model = MatchTestModels.Build(Ged);

    [Theory]
    [InlineData("@I2@", "parent")]
    [InlineData("@I3@", "parent")]
    [InlineData("@I4@", "child")]
    [InlineData("@I5@", "grandchild")]
    [InlineData("@I6@", "sibling")]
    [InlineData("@I7@", "nephew or niece")]
    [InlineData("@I8@", "grandparent")]
    [InlineData("@I9@", "uncle or aunt")]
    [InlineData("@I10@", "first cousin")]
    [InlineData("@I11@", null)]
    [InlineData("@I12@", null)]
    [InlineData("@I1@", null)]
    public void Of_NamesTheShortestChainOfParentAndChildLinks(string xref, string? expected) =>
        Assert.Equal(expected, new KinOfMatch(MatchTestModels.Person(Model, "@I1@")).Of(MatchTestModels.Person(Model, xref)));
}
