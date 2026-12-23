using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>FactWriter, reached through <c>SiteGenerator.Generate</c>: fact rows and phrases, death and burial rows, will and probate.</summary>
public class FactWriterTests
{
    [Fact]
    public void AnAttribute_IsARowOfItsValueDateAndPlace() =>
        Assert.Contains("<dt>Occupation</dt><dd>Miller, 1850 <span class=\"place\">at Salem, Mass.</span></dd>", SiteFixtures.FactsPageText);

    [Fact]
    public void ACensusAndAResidence_AreEachNamed_AndAResidenceSaysWhere()
    {
        string text = SiteFixtures.FactsPageText;

        Assert.Contains("<dt>Census</dt><dd>1860</dd>", text);
        Assert.Contains("<dt>Resided</dt><dd>Mill Street, 1845</dd>", text);
    }

    [Fact]
    public void AFactsDetails_FollowItsPlace() =>
        Assert.Contains("<dt>Died</dt><dd>1870 <span class=\"place\">at Salem, Mass.; cause: Pneumonia; age: 68 years</span></dd>", SiteFixtures.FactsPageText);

    [Fact]
    public void AFamilyAttribute_IsHeadedByItsType_AndAFamilyEventShowsItsDetails()
    {
        string text = SiteFixtures.FactsPageText;

        Assert.Contains("<dt>Licence</dt><dd>Held the tavern licence</dd>", text);
        Assert.Contains("<dt>Married</dt><dd>1828 <span class=\"place\">agency: First Parish</span></dd>", text);
    }

    [Fact]
    public void AWillAndItsProbate_ShareOneRow() =>
        Assert.Contains("<dt>Will</dt><dd>1879, proved 1880</dd>", SiteFixtures.FactsPageText);

    [Fact]
    public void AProbateWithNoWill_IsItsOwnRow() =>
        Assert.Contains("<dt>Probate</dt><dd>1890</dd>", SiteFixtures.FactsPageText);

    [Fact]
    public void AChildsPlace_IsSetOffWithADotInsteadOfAt()
    {
        string ged = """
            0 @I1@ INDI
            1 NAME Ned /Hill/
            1 SEX M
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Tom /Hill/
            1 SEX M
            1 BIRT
            2 DATE 1840
            2 PLAC Salem, Massachusetts
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            """;

        string page = FamilyPage(Generate55(ged));

        Assert.Contains("<dt>Born</dt><dd>1840 <span class=\"sub\">· Salem, Mass.</span></dd>", page);
    }

    [Fact]
    public void AParentWithOnlyABurial_ShowsItAsTheDeath()
    {
        string page = FamilyPage(Generate55(SiteFixtures.BurialGed));

        Assert.Contains("<dt>Died</dt><dd>8 February 1880", page);
        Assert.DoesNotContain("Buried</dt><dd>8 February 1880", page);
    }

    [Fact]
    public void AParentWithBothADeathAndABurial_ShowsBoth()
    {
        string page = FamilyPage(Generate55(SiteFixtures.BurialGed));

        Assert.Contains("<dt>Died</dt><dd>5 March 1890", page);
        Assert.Contains("<dt>Buried</dt><dd>7 March 1890", page);
    }

    [Fact]
    public void ADate_IsWrittenAsProse_AndTheNoteClosesTheRowAfterThePlace()
    {
        string ged = """
            0 @S1@ SOUR
            1 TITL Town Records
            0 @I1@ INDI
            1 NAME Ned /Hill/
            1 SEX M
            1 BIRT
            2 DATE ABT 04 MAY 1815
            2 PLAC Salem, Massachusetts
            2 SOUR @S1@
            1 DEAT
            2 DATE BET 1870 AND 1875
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Tom /Hill/
            1 SEX M
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            """;

        string page = FamilyPage(Generate55(ged));

        Assert.Contains("<dt>Born</dt><dd>about 4 May 1815 <span class=\"place\">at Salem, Mass.</span><sup>", page);
        Assert.Contains("<dt>Died</dt><dd>between 1870 and 1875", page);
    }

    [Theory]
    [InlineData("1 EVEN Left the loom by will\n2 TYPE Bequest\n2 DATE 9 OCT 1801\n2 PLAC Larkspur, New Hampshire",
        "; Bequest: Left the loom by will, in Larkspur, N.H., 9 Oct. 1801.")]
    [InlineData("1 EVEN Left the loom by will\n2 TYPE Bequest", "; Bequest: Left the loom by will.")]
    [InlineData("1 EVEN\n2 TYPE Bequest\n2 DATE 1801", "; Bequest 1801.")]
    public void ATypedFactsValue_FollowsItsTypeAndAColon(string fact, string phrase)
    {
        string ged = """
            0 @I1@ INDI
            1 NAME Ned /Hill/
            1 SEX M
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Tom /Hill/
            1 SEX M
            1 BIRT
            2 DATE 1788
            1 FAMC @F1@
            FACT
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            """.Replace("FACT", fact.Replace("\n", "\n"));

        Assert.Contains(phrase, FamilyPage(Generate55(ged)));
    }
}
