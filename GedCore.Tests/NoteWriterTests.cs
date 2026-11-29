using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>NoteWriter, reached through <c>SiteGenerator.Generate</c>: narrative notes and name-source notes.</summary>
public class NoteWriterTests
{
    static string HusbandPage(string husbandLines) =>
        FamilyPage(Generate55(SiteFixtures.MediaGedWithHusbandLines(husbandLines)));

    [Fact]
    public void CitedMultilineNote_RendersHtmlLineBreaks()
    {
        string html = HusbandPage("1 NOTE First paragraph.\n2 CONT Second paragraph.\n2 SOUR @S1@");

        Assert.Contains("First paragraph.<br>\r\nSecond paragraph.", html);
    }

    [Fact]
    public void MultiplePersonNotes_RenderInGedcomOrder()
    {
        string html = HusbandPage(
            "1 NOTE First biography entry.\n1 NOTE Second biography entry.\n2 SOUR @S1@\n1 NOTE Third biography entry.");

        int first = html.IndexOf("First biography entry.", StringComparison.Ordinal);
        int second = html.IndexOf("Second biography entry.", StringComparison.Ordinal);
        int third = html.IndexOf("Third biography entry.", StringComparison.Ordinal);
        Assert.True(first >= 0 && first < second && second < third);
        Assert.Contains("Family papers", html);
    }

    [Fact]
    public void HtmlNote_EachParagraphIsStyledLikeAPlainNote_OpeningWithNote()
    {
        string html = HusbandPage(
            "1 NOTE <p>He was <b>widely</b> respected.</p><p>He kept bees.</p>\n2 MIME text/html");

        Assert.Contains("<p class=\"bio-inline\">NOTE: He was <b>widely</b> respected.</p>\r\n<p class=\"bio-inline\">He kept bees.</p>", html);
        Assert.DoesNotContain("<div class=\"bio-inline\">", html);
    }

    [Fact]
    public void ACitedFamilyNote_IsAParagraphWithItsFootnote() =>
        Assert.Matches("<p class=\"bio-inline\">The family's pew was No. 12.<sup>.*?</sup></p>", SiteFixtures.FactsPage);

    [Fact]
    public void MarkupInANoteOnAName_IsShownAsTextInThePageBody()
    {
        string html = AllHtml(Generate70(SiteFixtures.MarkupGed));

        Assert.Contains("Known as &lt;script&gt;alert(3)&lt;/script&gt; the elder", html);
        Assert.DoesNotContain("<script", html);
    }

    [Fact]
    public void ANameCitedToARealSource_IsListedAsNameSource_WithItsFootnote()
    {
        string ged = """
            0 @S1@ SOUR
            1 TITL Name register
            0 @I1@ INDI
            1 NAME John /Smith/
            2 SOUR @S1@
            1 SEX M
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Mary /Smith/
            1 SEX F
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            """;

        string page = FamilyPage(Generate55(ged));

        Assert.Contains("<p class=\"bio-inline note-src\">Name source:<sup><a class=\"fn\" href=\"#s1\">[1]</a></sup></p>", page);
        Assert.Contains("<li id=\"s1\" value=\"1\">Name register.</li>", page);
    }
}
