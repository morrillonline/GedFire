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

        // The generator drops a leading "p. " from a page, and joins the second page of the source to the first.
        Assert.True(Count(html, ", 40, 41.") + Count(html, ", 40, 41;") > 0, "pages 40 and 41 are not joined");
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

    // Two citations of one source on the birth, then one on the death: a full note, then a short one.
    static string TwoNotes(string author, string title, string publication, params string[] pages)
    {
        string cites = string.Concat(pages.Select(p => $"\n2 SOUR @S1@\n3 PAGE {p}"));
        return FamilyPage(Generate70($"""
            0 @S1@ SOUR
            1 AUTH {author}
            1 TITL {title}
            1 PUBL {publication}
            0 @I1@ INDI
            1 NAME Abraham /Test/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800{cites}
            1 DEAT
            2 DATE 1 JAN 1880{cites}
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
    }

    [Fact]
    public void ASeriesStandsOutsideTheParentheses() =>
        Assert.Contains("Ann Reed, ed., <i>Vale Papers</i>, Vale Series 30 (Vale: Ames Press, 1910), 19.",
            TwoNotes("Ann Reed, ed.", "Vale Papers", "Vale Series 30; Vale: Ames Press, 1910", "19"));

    [Theory]
    [InlineData("Ann Reed, ed.", "Reed")]
    [InlineData("John Van Vale, Jr.", "Van Vale")]
    [InlineData("Vale, John", "Vale")]
    [InlineData("Ann Reed and John Vale", "Reed and Vale")]
    [InlineData("Town of Vale", "Town of Vale")]
    public void AShortNote_NamesTheAuthorBySurname(string author, string surname) =>
        Assert.Contains($">{surname}, <i>Vale Papers</i>, 19.", TwoNotes(author, "Vale Papers", "Vale, 1910", "19"));

    [Theory]
    [InlineData("The history of Vale, New Hampshire", "History of Vale")]
    [InlineData("Vale Records: deaths and burials", "Vale Records")]
    [InlineData("Births, Marriages, and Deaths", "Births, Marriages, and Deaths")]
    public void AShortNote_ShortensTheTitle(string title, string shortened) =>
        Assert.Contains($">Reed, <i>{shortened}</i>, 19.", TwoNotes("Ann Reed", title, "Vale, 1910", "19"));

    [Fact]
    public void PagesOfOneSource_AreJoinedByCommasWithinAVolume_AndSemicolonsBetweenVolumes()
    {
        string html = TwoNotes("Ann Reed", "Vale Rolls", "Vale, 1885",
            "1:565", "3:582", "2:722", "1:617", "3:206, 273", "3:231");

        const string pages = "1:565, 617; 2:722; 3:206, 231, 273, 582.";
        Assert.Contains($"(Vale, 1885), {pages}", html);
        Assert.Contains($">Reed, <i>Vale Rolls</i>, {pages}", html);
    }

    [Fact]
    public void ALocationThatIsMoreThanPageNumbers_IsNotJoined() =>
        Assert.Contains(", 12; family no. 3.", TwoNotes("Ann Reed", "Vale Rolls", "Vale, 1885", "12", "family no. 3"));

    [Fact]
    public void ACitationsLinkedWebAddress_FollowsThePageInTheFullNoteOnly()
    {
        string html = FamilyPage(Generate70("""
            0 @S1@ SOUR
            1 AUTH Ann Reed
            1 TITL Vale Rolls
            1 PUBL Vale, 1885
            0 @M1@ OBJE
            1 FILE https://example.org/rolls/19
            2 FORM text/html
            0 @I1@ INDI
            1 NAME Abraham /Test/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800
            2 SOUR @S1@
            3 PAGE 19
            3 OBJE @M1@
            1 DEAT
            2 DATE 1 JAN 1880
            2 SOUR @S1@
            3 PAGE 20
            3 OBJE @M1@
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

        Assert.Contains("(Vale, 1885), 19, https://example.org/rolls/19.", html);
        Assert.Contains(">Reed, <i>Vale Rolls</i>, 20.", html);
    }

    [Fact]
    public void AComposedSourceNotesAddressAndAccessDate_AreNotPrinted()
    {
        string html = FamilyPage(Generate70("""
            0 @S1@ SOUR
            1 TITL Vale Register
            1 NOTE Vale Register, online at https://example.org/register (accessed 1 JAN 2026).
            0 @I1@ INDI
            1 NAME Abraham /Test/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800
            2 SOUR @S1@
            3 PAGE 4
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

        Assert.Contains("Vale Register, 4.", html);
        Assert.DoesNotContain("https://example.org/register", html);
        Assert.DoesNotContain("accessed", html);
    }

    [Fact]
    public void AnItemsTitle_IsPrintedInTheFullNoteOnly()
    {
        string html = FamilyPage(Generate70("""
            0 @S1@ SOUR
            1 AUTH Ann Reed
            1 TITL Vale Deeds
            1 PUBL Vale, 1885
            0 @M1@ OBJE
            1 FILE https://example.org/deeds/1
            2 FORM text/html
            2 TITL Vale to Reed, 1801.
            0 @M2@ OBJE
            1 FILE https://example.org/deeds/2
            2 FORM text/html
            2 TITL Reed to Vale, 1802
            0 @I1@ INDI
            1 NAME Abraham /Test/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800
            2 SOUR @S1@
            3 PAGE 19
            3 OBJE @M1@
            2 SOUR @S1@
            3 PAGE 20
            3 OBJE @M2@
            1 DEAT
            2 DATE 1 JAN 1880
            2 SOUR @S1@
            3 PAGE 19
            3 OBJE @M1@
            2 SOUR @S1@
            3 PAGE 20
            3 OBJE @M2@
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

        Assert.Contains("(Vale, 1885), 19, Vale to Reed, 1801, https://example.org/deeds/1; 20, Reed to Vale, 1802.", html);
        Assert.Contains(">Reed, <i>Vale Deeds</i>, 19, 20.", html);
    }
}
