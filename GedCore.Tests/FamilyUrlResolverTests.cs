using GedCore.Ged55;
using GedFire.Gen;

namespace GedCore.Tests;

/// <summary>FamilyUrlResolver: the page name a family gets.</summary>
public class FamilyUrlResolverTests
{
    static string UrlOfHusbandNamed(string givenName)
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse($"""
            0 @I1@ INDI
            1 NAME {givenName} /Smith/
            1 SEX M
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Jane /Smith/
            1 SEX F
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            """));
        return new FamilyUrlResolver().FamilyUrl(model.Families["@F1@"]);
    }

    [Theory]
    [InlineData("Tom <Jerry>", "SmithTomJerry-x-x.html")]
    [InlineData("Ann:Marie", "SmithAnnMarie-x-x.html")]
    [InlineData("Al|Bo", "SmithAlBo-x-x.html")]
    [InlineData("Ed#2", "SmithEd2-x-x.html")]
    [InlineData("Jo%e", "SmithJoe-x-x.html")]
    [InlineData("Ab*cd", "SmithAbcd-x-x.html")]
    public void CharactersInvalidInAFileNameOrMeaningfulInAUrl_AreLeftOutOfThePageName(string givenName, string expected)
    {
        string url = UrlOfHusbandNamed(givenName);

        Assert.Equal(expected, url);
        Assert.True(url.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
    }

    [Fact]
    public void AnAmpersand_IsKept()
    {
        Assert.Equal("SmithA&B-x-x.html", UrlOfHusbandNamed("A&B"));
    }

    [Fact]
    public void ASecondFamilyWithTheSamePageName_GetsALetterSuffix()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @I1@ INDI
            1 NAME Tom /Smith/
            1 SEX M
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Tom /Smith/
            1 SEX M
            1 FAMS @F2@
            0 @I3@ INDI
            1 NAME Kid /Smith/
            1 FAMC @F1@
            0 @I4@ INDI
            1 NAME Kid /Smith/
            1 FAMC @F2@
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I3@
            0 @F2@ FAM
            1 HUSB @I2@
            1 CHIL @I4@
            """));
        var resolver = new FamilyUrlResolver();

        Assert.Equal("SmithTom-x-x.html", resolver.FamilyUrl(model.Families["@F1@"]));
        Assert.Equal("SmithTom-x-xA.html", resolver.FamilyUrl(model.Families["@F2@"]));
    }
}
