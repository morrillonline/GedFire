using GedFire.Match;

namespace GedCore.Tests;

public class LatestLifeFactTests
{
    const string Ged = """
        0 @I1@ INDI
        1 NAME Moses /Marlow/
        1 BIRT
        2 DATE 1700
        1 RESI
        2 DATE 1760
        1 PROB
        2 DATE 1765
        1 CENS
        2 DATE 1740
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Ezra /Marlow/
        1 BIRT
        2 DATE 1729
        1 FAMC @F1@
        0 @I3@ INDI
        1 NAME Moses /Marlow/
        1 BURI
        2 DATE 1790
        1 WILL
        2 DATE 1795
        0 @I4@ INDI
        1 NAME Moses /Marlow/
        1 CENS
        2 DATE 1728
        1 FAMS @F2@
        0 @I5@ INDI
        1 NAME Moses /Marlow/
        0 @F1@ FAM
        1 HUSB @I1@
        1 MARR
        2 DATE 1728
        1 CHIL @I2@
        0 @F2@ FAM
        1 HUSB @I4@
        1 MARR
        2 DATE 1728
        """;

    static readonly GedFire.Gen.GedModel Model = MatchTestModels.Build(Ged);

    static string? Of(string xref) => LatestLifeFact.Of(MatchTestModels.Person(Model, xref))?.Text;

    [Fact]
    public void WithNoDeath_TheLatestEventMarriageOrChildBirth_IgnoringResidenceAndProbate() =>
        Assert.Equal("CENS 1740", Of("@I1@"));

    [Fact]
    public void ADatedBurialStandsForTheDeath() =>
        Assert.Equal("BURI 1790", Of("@I3@"));

    [Fact]
    public void ATie_GoesToHisOwnEventBeforeAMarriage() =>
        Assert.Equal("CENS 1728", Of("@I4@"));

    [Fact]
    public void NoDatedFact_GivesNone() =>
        Assert.Null(Of("@I5@"));
}
