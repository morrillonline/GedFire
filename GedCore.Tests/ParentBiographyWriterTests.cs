using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>ParentBiographyWriter, reached through <c>SiteGenerator.Generate</c>: the parents' notes below the couple cards.</summary>
public class ParentBiographyWriterTests
{
    const string HusbandNote = "1 NOTE Asa was a cooper.\n2 CONT\n2 CONT By 1880 he kept bees.\n2 SOUR @S1@\n";
    const string WifeNote = "1 NOTE Dora kept the accounts.\n";

    // Ned is childless, so his card is his only record and carries his note.
    static string Page(string husbandNote, string wifeNote) => FamilyPage(Generate55(
        "0 @S1@ SOUR\n1 TITL Town book\n"
        + "0 @I1@ INDI\n1 NAME Asa /Thorne/\n1 SEX M\n" + husbandNote + "1 FAMS @F1@\n"
        + "0 @I2@ INDI\n1 NAME Dora /Pell/\n1 SEX F\n" + wifeNote + "1 FAMS @F1@\n"
        + "0 @I3@ INDI\n1 NAME Ned /Thorne/\n1 SEX M\n1 NOTE Ned went to sea.\n1 FAMC @F1@\n"
        + "0 @F1@ FAM\n1 HUSB @I1@\n1 WIFE @I2@\n1 CHIL @I3@\n"));

    [Fact]
    public void TheParentsNotes_AreOneSectionBetweenTheCoupleCardsAndTheChildren_EachUnderTheParentsName()
    {
        string page = Page(HusbandNote, WifeNote);

        Assert.Contains(
            "</div>\r\n</div>\r\n"
            + "<section class=\"bio\">\r\n"
            + "<h3>Asa Thorne</h3>\r\n"
            + "<p>Asa was a cooper.</p>\r\n"
            + "<p>By 1880 he kept bees.<sup><a class=\"fn\" href=\"#s1\">[1]</a></sup></p>\r\n"
            + "<h3>Dora Pell</h3>\r\n"
            + "<p>NOTE: Dora kept the accounts.</p>\r\n"
            + "</section>\r\n"
            + "<section class=\"fam-children\">",
            page);
    }

    [Fact]
    public void AParentWithNoNote_IsLeftOutOfTheSection()
    {
        string page = Page("", WifeNote);

        Assert.Contains("<section class=\"bio\">\r\n<h3>Dora Pell</h3>", page);
        Assert.DoesNotContain("<h3>Asa Thorne</h3>", page);
    }

    [Fact]
    public void ParentsWithNoNotes_GetNoSection_AndAChildsNoteStaysOnTheChildsCard()
    {
        string page = Page("", "");

        Assert.DoesNotContain("<section class=\"bio\">", page);
        Assert.Contains("</dl>\r\n<p class=\"bio-inline\">NOTE: Ned went to sea.</p>\r\n</div>", page);
    }
}
