using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>MarriageWriter, reached through <c>SiteGenerator.Generate</c>: the marriage lines of a card.</summary>
public class MarriageWriterTests
{
    static string BurialPage(string gedText) => FamilyPage(Generate55(gedText));

    [Fact]
    public void ASpouseToldOnlyInTheLine_HasTheirNamesCitationAfterTheirName()
    {
        string ged = """
            0 @S1@ SOUR
            1 TITL County directory
            0 @I1@ INDI
            1 NAME Amos /Vale/
            1 SEX M
            1 FAMC @F1@
            1 FAMS @F2@
            0 @I2@ INDI
            1 NAME Helen /Reed/
            2 SOUR @S1@
            1 SEX F
            1 BIRT
            2 DATE 1839
            1 FAMS @F2@
            0 @I3@ INDI
            1 NAME Ezra /Vale/
            1 SEX M
            1 FAMS @F1@
            0 @F1@ FAM
            1 HUSB @I3@
            1 CHIL @I1@
            0 @F2@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 MARR
            2 DATE 1860
            """;

        string page = FamilyPage(Generate55(ged));

        Assert.Contains("Helen Reed<sup><a class=\"fn\" id=\"r1\" href=\"#s1\">[1]</a></sup> — m. 1860", page);
        Assert.Contains("<li id=\"s1\" value=\"1\">County directory. <a class=\"fn-back\" href=\"#r1\" aria-label=\"Back to the text\">&#8617;</a></li>", page);
        Assert.DoesNotContain("Name source", page);
    }

    [Fact]
    public void ASpouseWithOnlyABurial_IsShownWithAD()
    {
        string page = BurialPage(SiteFixtures.BurialGed);

        Assert.Contains("Bob b. 6 June 1840; d. 12 December 1900.", page);
    }

    [Fact]
    public void ASpouseWithADeathAndABurial_IsShownWithBoth()
    {
        string both = SiteFixtures.BurialGed.Replace("\r\n", "\n")
            .Replace("1 BURI\n2 DATE 12 DEC 1900", "1 DEAT\n2 DATE 10 DEC 1900\n1 BURI\n2 DATE 12 DEC 1900");

        string page = BurialPage(both);

        Assert.Contains("d. 10 December 1900; bur. 12 December 1900.", page);
    }

    [Fact]
    public void ChildWithoutOwnPage_ShowsSpouseBirthDeathInline()
    {
        // Child (I3) has no family page (married to I4 but no children together).
        // I4 is not childless — she has a child in another family (F3).
        // A child with no page of their own is told in full, so I4's birth year 1852
        // and death year 1920 are shown inline.
        string ged = """
            0 @I1@ INDI
            1 NAME Parent /A/
            1 SEX M
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Mother /B/
            1 SEX F
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Child /A/
            1 SEX M
            1 FAMC @F1@
            1 FAMS @F2@
            0 @I4@ INDI
            1 NAME Spouse /D/
            1 SEX F
            1 BIRT
            2 DATE 5 MAY 1852
            1 DEAT
            2 DATE 10 OCT 1920
            1 FAMS @F2@
            1 FAMS @F3@
            0 @I5@ INDI
            1 NAME Other /Man/
            1 SEX M
            1 FAMS @F3@
            0 @I6@ INDI
            1 NAME Kid /Man/
            1 SEX M
            1 FAMC @F3@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I3@
            0 @F2@ FAM
            1 HUSB @I3@
            1 WIFE @I4@
            0 @F3@ FAM
            1 HUSB @I5@
            1 WIFE @I4@
            1 CHIL @I6@
            """;

        var files = Generate55(ged);
        string parentPage = files.Values.First(h => h.Contains("Parent A") || h.Contains("Parent /A/") || (h.Contains("Parent") && h.Contains("Mother")));

        // I4's birth year must appear inline
        Assert.Contains("1852", parentPage);
        // I4's death year too
        Assert.Contains("1920", parentPage);
    }

    [Fact]
    public void ASpouseWithACardOfTheirOwn_IsSummarizedByTheirVitals_NotEveryFact()
    {
        string text = SiteFixtures.FactsPageText;

        Assert.Contains("Bea Ward</a> — m. 1860<br><span class=\"sub\">Bea b. 1830.</span>", text);
        Assert.DoesNotContain("Weaver", text);
    }

    [Fact]
    public void ASpouseToldOnlyInline_HasTheirFactsAndNotes_AndTheMarriageItsDivorceAndNotes()
    {
        string text = SiteFixtures.FactsPageText;

        Assert.Contains("Silas Penn — engagement 1854; divorce 1862<br>", text);
        Assert.Contains("NOTE: They lived apart.", text);
        Assert.Contains("NOTE: Silas sold tinware.", text);
    }

    [Fact]
    public void ASpouseToldOnlyInline_HasTheirVitalsDetails_AndTheirOtherMarriageInFull()
    {
        string text = SiteFixtures.FactsPageText;

        Assert.Contains("Silas occupation Peddler; d. 1890 (cause: Fever); m. (2) Kate Lowe — m. 1865; divorce 1866.", text);
        Assert.Contains("NOTE: Silas and Kate parted.", text);
    }

    [Theory]
    [InlineData("1 WILL\n2 DATE 1850\n1 PROB\n2 DATE 1851", "Ann leaving a will dated 1850, proved 1851.</span>")]
    [InlineData("1 PROB\n2 DATE 1851", "Ann leaving a will proved 1851.</span>")]
    public void ASpouseToldOnlyInline_HasTheirWillAndProbateInOneClause(string spouseFacts, string expected)
    {
        string ged = $"""
            0 @I1@ INDI
            1 NAME Ned /Hill/
            1 SEX M
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Tom /Hill/
            1 SEX M
            1 FAMC @F1@
            1 FAMS @F2@
            0 @I3@ INDI
            1 NAME Ann /Pike/
            1 SEX F
            {spouseFacts}
            1 FAMS @F2@
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            0 @F2@ FAM
            1 HUSB @I2@
            1 WIFE @I3@
            """;

        string page = FamilyPage(Generate55(ged));

        Assert.Contains(expected, page);
    }

    [Fact]
    public void ASummarizedSpouseWithNothingToSummarize_GetsNoEmptyLine()
    {
        // Sue's husband Pa has his own card on his father's page, and only an occupation, which a summary leaves out.
        var model = Build70("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Ned /Hill/
            1 SEX M
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Sue /Hill/
            1 SEX F
            1 FAMC @F1@
            1 FAMS @F2@
            0 @I3@ INDI
            1 NAME Pa /Moss/
            1 SEX M
            1 OCCU Smith
            1 FAMC @F3@
            1 FAMS @F2@
            0 @I4@ INDI
            1 NAME Old /Moss/
            1 SEX M
            1 FAMS @F3@
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            0 @F2@ FAM
            1 HUSB @I3@
            1 WIFE @I2@
            1 MARR
            2 DATE 1880
            0 @F3@ FAM
            1 HUSB @I4@
            1 CHIL @I3@
            0 TRLR
            """);

        string page = Generate(model).Single(f => f.Key.StartsWith("HillNed")).Value;

        Assert.Contains("Pa Moss</a> — m. 1880</p>", page);
        Assert.DoesNotContain("<span class=\"sub\"></span>", page);
    }

    [Fact]
    public void AWifesOtherMarriageWithChildren_NamesHerHusband_AndLinksTheirPage() =>
        Assert.Matches("<span class=\"ord\">\\(2\\)</span> <a href=\"[^\"]+\">Hugh Moss</a> <a class=\"tofam\"", SiteFixtures.FactsPageText);

    [Fact]
    public void AChildlessEarlierOrLaterMarriage_IsToldInFullInTheAlsoMarriedRow()
    {
        string text = SiteFixtures.FactsPageText;

        Assert.Contains("<dt>Also m.</dt><dd>\r\n<p class=\"marr\"><span class=\"ord\">(2)</span> Joan Reed — engagement 1839; m. 1840; divorce 1842<br>", text);
        Assert.Contains("<span class=\"sub\">Joan b. 1815.</span>", text);
        Assert.Contains("NOTE: They parted quickly.", text);
        Assert.Contains("NOTE: Joan kept a shop.", text);
    }

    [Fact]
    public void AChildlessCouplesOwnCitation_IsFootnotedOnTheSpousesName() =>
        Assert.Matches("Joan Reed<sup>.*?</sup> — engagement 1839", SiteFixtures.FactsPage);
}
