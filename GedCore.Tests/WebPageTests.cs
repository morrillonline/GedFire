using GedFire.Gen;
using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

public class WebPageTests
{
    [Fact]
    public void AFootnote_AddsANumberedMarkerAtItsPlace_AndASourcesEntryThatLinksBack()
    {
        var page = new WebPage();
        page.Write("Born in Salem");

        page.AddFootnote("Town Records.");

        Assert.Equal(1, page.FootnoteNumber);
        Assert.Equal(
            "Born in Salem<sup><a class=\"fn\" id=\"r1\" href=\"#s1\">1</a></sup>" +
            "<section class=\"sources\" aria-labelledby=\"sources\">\r\n<h3 class=\"sec\" id=\"sources\">Sources</h3>\r\n<ol class=\"src\">\r\n" +
            "<li id=\"s1\" value=\"1\">Town Records. <a class=\"fn-back\" href=\"#r1\" aria-label=\"Back to the text\">&#8617;</a></li>\r\n" +
            "</ol>\r\n</section>\r\n",
            page.FinalizeBody());
    }

    [Fact]
    public void FootnotesAtDifferentPlaces_AreNumberedInOrder()
    {
        var page = new WebPage();
        page.Write("a");
        page.AddFootnote("First.");
        page.Write("b");
        page.AddFootnote("Second.");

        string body = page.FinalizeBody();

        Assert.Equal(2, page.FootnoteNumber);
        Assert.Contains("a<sup><a class=\"fn\" id=\"r1\" href=\"#s1\">1</a></sup>b<sup><a class=\"fn\" id=\"r2\" href=\"#s2\">2</a></sup>", body);
        Assert.Contains("<li id=\"s1\" value=\"1\">First. <a class=\"fn-back\" href=\"#r1\"", body);
        Assert.Contains("<li id=\"s2\" value=\"2\">Second. <a class=\"fn-back\" href=\"#r2\"", body);
    }

    [Fact]
    public void FootnotesAtOnePlace_ShareOneNote_InTheOrderCited_AndTheNextNoteTakesTheNextNumber()
    {
        var page = new WebPage();
        page.Write("a");
        page.AddFootnote("First.");
        page.AddFootnote("Second.");
        page.AddFootnote("Third (p. 4).");
        page.Write("b");
        page.AddFootnote("Fourth.");

        string body = page.FinalizeBody();

        Assert.Equal(2, page.FootnoteNumber);
        Assert.Equal(1, Count(body, "href=\"#s1\""));
        Assert.Contains("<li id=\"s1\" value=\"1\">First; Second; Third (p. 4). <a class=\"fn-back\" href=\"#r1\"", body);
        Assert.Contains("b<sup><a class=\"fn\" id=\"r2\" href=\"#s2\">2</a></sup>", body);
        Assert.Contains("<li id=\"s2\" value=\"2\">Fourth. <a class=\"fn-back\" href=\"#r2\"", body);
    }

    [Fact]
    public void WithoutFootnotes_TheBodyIsJustWhatWasWritten()
    {
        var page = new WebPage();
        page.Write("<p>Plain.</p>");

        Assert.Equal("<p>Plain.</p>", page.FinalizeBody());
    }

    [Fact]
    public void SourcesCitedAtOnePoint_AreSeparatedBySemicolons()
    {
        string ged = """
            0 @S1@ SOUR
            1 AUTH First Author
            1 TITL First Book
            0 @S2@ SOUR
            1 AUTH Second Author
            1 TITL Second Book
            0 @I1@ INDI
            1 NAME Abel /Chained/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800
            2 SOUR @S1@
            2 SOUR @S2@
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Mary /Chained/
            1 SEX F
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Child /Chained/
            1 SEX M
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I3@
            """;

        var files = Generate55(ged);
        string famPage = files.Single(f => !f.Key.StartsWith("index")).Value;

        Assert.Contains("; Second Author", famPage);
        Assert.DoesNotContain("See also", famPage);
    }
}
