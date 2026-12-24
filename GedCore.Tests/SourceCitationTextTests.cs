using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>SourceCitationText, reached through <c>SiteGenerator.Generate</c>: the bibliographic text of a footnote.</summary>
public class SourceCitationTextTests
{
    static string BirthCitedWith(string pageLine, string publicationLine = "1 PUBL New York 1900") => FamilyPage(Generate55($"""
        0 @S1@ SOUR
        1 AUTH John Author
        1 TITL Some Book
        {publicationLine}
        0 @I1@ INDI
        1 NAME Abraham /Test/
        1 SEX M
        1 BIRT
        2 DATE 1 JAN 1800
        2 SOUR @S1@
        {pageLine}
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Mary /Test/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Child /Test/
        1 SEX M
        1 FAMC @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        """));

    [Fact]
    public void TwoPagesOfOneSourceOnOneFact_EachPageAppearsOnceInTheGeneratedSite()
    {
        string html = AllHtml(Generate55(SiteFixtures.RegisterGed));

        // The generator drops a leading "p. " from a page, and the second page of the source follows the first alone.
        int page40 = Count(html, ", 40.") + Count(html, ", 40;");
        Assert.True(page40 > 0, "page 40 is not rendered");
        Assert.Equal(page40, Count(html, "; 41.") + Count(html, "; 41;"));
    }

    [Theory]
    [InlineData("3 PAGE p. 40")]
    [InlineData("3 PAGE P. 40")]
    [InlineData("3 PAGE page 40")]
    [InlineData("3 PAGE 40")]
    public void ALeadingPageWord_IsDroppedFromThePage(string pageLine) =>
        Assert.Contains(", 40.", BirthCitedWith(pageLine));

    [Theory]
    [InlineData("3 PAGE vol. 2, p. 114", ", 2:114.")]
    [InlineData("3 PAGE vol. 3, pp. 19-21", ", 3:19-21.")]
    public void AVolumeAndPage_AreWrittenVolumeColonPage(string pageLine, string expected) =>
        Assert.Contains(expected, BirthCitedWith(pageLine));

    [Fact]
    public void ASourceWithNoPublicationDetails_HasNoSpaceBeforeThePage() =>
        Assert.Contains(">John Author, Some Book, 12.", BirthCitedWith("3 PAGE 12", publicationLine: ""));

    [Fact]
    public void AnUnpublishedRecordsTitle_StaysRoman()
    {
        string html = AllHtml(Generate70(SiteFixtures.CommentaryGed));

        Assert.Contains("Parish Clerk, Parish Register", html);
        Assert.DoesNotContain("<i>", html);
    }

    [Fact]
    public void ASourceWithoutANote_IsBuiltFromItsAuthorTitlePublicationAndPage() =>
        Assert.Contains("John Author, <i>Some Book</i> (New York 1900), 12.", BirthCitedWith("3 PAGE 12"));

    [Theory]
    [InlineData("1 PUBL New York 1900", "Author, History of Vale.", "Author, <i>History of Vale</i>, 13.")]
    [InlineData("1 PUBL New York 1900", "Author, Vale Book", "Author, Vale Book, 13.")]
    [InlineData("1 REPO @VOID@", "Author, History of Vale", "Author, History of Vale, 13.")]
    public void ALaterCitation_PrintsTheSourcesAbbreviation_ItalicWhereItBeginsAPublishedTitle(
        string publication, string abbreviation, string expected)
    {
        string html = AllHtml(Generate55($"""
            0 @S1@ SOUR
            1 AUTH John Author
            1 TITL The history of Vale, New Hampshire
            1 ABBR {abbreviation}
            {publication}
            0 @I1@ INDI
            1 NAME Abraham /Test/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800
            2 SOUR @S1@
            3 PAGE 12
            1 DEAT
            2 DATE 1 JAN 1860
            2 SOUR @S1@
            3 PAGE 13
            1 FAMS @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I3@
            0 @I2@ INDI
            1 NAME Mary /Test/
            1 SEX F
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Child /Test/
            1 FAMC @F1@
            """));

        Assert.Contains(expected, html);
    }

    [Fact]
    public void AnImportedNoteThatAlreadyNamesTheAuthorAnotherWay_IsNotGivenTheAuthorAgain()
    {
        string ged = SiteFixtures.CommentaryGed
            .Replace("1 AUTH Parish Clerk", "1 AUTH Clerk, Parish")
            .Replace("1 TITL Parish Register", "1 TITL Parish Register\n1 NOTE The Parish Clerk, Parish Register (Salem, 1801).");

        string html = AllHtml(Generate70(ged));

        Assert.Contains(">The Parish Clerk, Parish Register (Salem, 1801), ", html);
        Assert.DoesNotContain("Clerk, Parish,", html);
    }

    [Fact]
    public void SourceWithNote_UsesNoteAsCitation_StripsSourceMediumAndAddsPage()
    {
        // Source has both structured fields (AUTH/TITL/PUBL) AND a pre-formatted NOTE.
        // The NOTE-based path should be used (cleaner), and:
        //   - "Source Medium: Book" must be stripped from the output
        //   - The page number must appear in the citation
        //   - The structured-field PUBL text must NOT appear (it has "Name: " artifacts)
        string ged = """
            0 @S1@ SOUR
            1 AUTH Jane Writer
            1 TITL Family History Book
            1 PUBL Name: Boston : Ancestry Press, 1950;
            1 NOTE
            2 CONC Jane Writer, Family History Book (Boston : Ancestry Press, 1950), Source Medium: Book
            2 CONT .
            0 @I1@ INDI
            1 NAME Alice /Brown/
            1 SEX F
            1 BIRT
            2 DATE 3 MAR 1820
            2 SOUR @S1@
            3 PAGE 77
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Bob /Brown/
            1 SEX M
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Child /Brown/
            1 SEX M
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I2@
            1 WIFE @I1@
            1 CHIL @I3@
            """;

        string famPage = FamilyPage(Generate55(ged));

        // NOTE-based citation should appear with clean publication info
        Assert.Contains("Boston : Ancestry Press, 1950", famPage);
        // Page number must be incorporated
        Assert.Contains("77", famPage);
        // "Source Medium" is FTM metadata — must not appear in output
        Assert.DoesNotContain("Source Medium", famPage);
        // The PUBL field's "Name: " artifact must not appear
        Assert.DoesNotContain("Name: Boston", famPage);
    }
}
