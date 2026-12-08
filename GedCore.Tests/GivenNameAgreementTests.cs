using GedCore.Matching;
using GedFire.Match;

namespace GedCore.Tests;

public class GivenNameAgreementTests
{
    const string Ged = """
        0 @I1@ INDI
        1 NAME Moses /Marlow/
        1 SEX M
        0 @I2@ INDI
        1 NAME M. /Marlow/
        1 SEX M
        0 @I3@ INDI
        1 NAME Amos /Marlow/
        1 SEX M
        0 @I4@ INDI
        1 NAME William Henry /Marlow/
        1 SEX M
        0 @I5@ INDI
        1 NAME Frederick /Marlow/
        1 SEX M
        0 @I6@ INDI
        1 NAME Unknown /Marlow/
        1 SEX M
        """;

    static readonly GivenNameAgreement Agreement = new(NicknameDirectory.LoadEmbedded());
    static readonly GedFire.Gen.GedModel Model = MatchTestModels.Build(Ged);

    [Theory]
    [InlineData("Moses Marlow", "@I1@", "same")]
    [InlineData("Moses Marlow", "@I2@", "same")]
    [InlineData("Moses Marlow", "@I3@", "near")]
    [InlineData("moses marlowe", "@I1@", "same")]
    [InlineData("Bill Marlow", "@I4@", "same")]
    [InlineData("Henry Marlow", "@I4@", "near")]
    [InlineData("Fred Marlow", "@I5@", "same")]
    [InlineData("Moses Marlow", "@I6@", "near")]
    [InlineData("Unknown Marlow", "@I1@", "near")]
    public void Of_ComparesTheFirstGivenNames(string recordName, string xref, string expected) =>
        Assert.Equal(expected, Agreement.Of(recordName, MatchTestModels.Person(Model, xref)));
}
