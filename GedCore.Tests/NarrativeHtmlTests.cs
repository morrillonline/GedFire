using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>NarrativeHtml, reached through <c>SiteGenerator.Generate</c>: a note's HTML is reduced to the inline formatting a page keeps.</summary>
public class NarrativeHtmlTests
{
    static string PageWithHtmlNote(string noteHtml) =>
        ContentOf(FamilyPage(Generate55(SiteFixtures.MediaGedWithHusbandLines("1 NOTE " + noteHtml + "\n2 MIME text/html"))));

    // The page from its breadcrumb on: what the notes and facts render, the Register sketch included, without the print controls.
    static string ContentOf(string page) => page[page.IndexOf("<nav class=\"crumb\"", StringComparison.Ordinal)..];

    [Fact]
    public void HtmlNote_RendersPortableFormattingAndStripsUnsafeMarkup()
    {
        string html = PageWithHtmlNote(
            "Named after <i onclick=\"bad()\">The Odyssey</i><script>alert(1)</script><a href=\"https://bad.example\"> safely</a>.");

        Assert.Contains("Named after <i>The Odyssey</i> safely.", html);
        Assert.DoesNotContain("onclick", html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("alert(1)", html);
        Assert.DoesNotContain("https://bad.example", html);
    }

    [Fact]
    public void TheInlineFormattingTags_AreKept()
    {
        string html = PageWithHtmlNote(
            "Line one<br>line two with <b>bold</b>, <i>it</i>, <u>un</u>, <s>st</s>, H<sub>2</sub>O and m<sup>2</sup>.");

        Assert.Contains("NOTE: Line one<br>line two with <b>bold</b>, <i>it</i>, <u>un</u>, <s>st</s>, H<sub>2</sub>O and m<sup>2</sup>.</p>", html);
    }

    [Fact]
    public void AStyleElement_IsDroppedWithItsContent()
    {
        string html = PageWithHtmlNote("Kept<style>p { color: red }</style> text");

        Assert.Contains("NOTE: Kept text</p>", html);
        Assert.DoesNotContain("color", html);
    }

    [Fact]
    public void AnyOtherTag_IsUnwrappedToItsContent()
    {
        string html = PageWithHtmlNote("<span class=\"x\" onclick=\"bad()\">plain</span> and <em>emphasis</em>");

        Assert.Contains("NOTE: plain and emphasis</p>", html);
        Assert.DoesNotContain("<span class=\"x\"", html);
        Assert.DoesNotContain("<em>", html);
    }

    [Fact]
    public void AParagraphAndADiv_AreEachAParagraphOfTheirOwn()
    {
        string html = PageWithHtmlNote("<p>First.</p><div>Second.</div>");

        Assert.Contains("NOTE: First.</p>\r\n<p>Second.</p>", html);
    }

    [Fact]
    public void InlineContentBetweenBlocks_FormsParagraphsOfItsOwn()
    {
        string html = PageWithHtmlNote("Intro<p>Body</p>Outro");

        Assert.Contains("NOTE: Intro</p>\r\n<p>Body</p>\r\n<p>Outro</p>", html);
    }

    [Fact]
    public void TextIsEscaped()
    {
        string html = PageWithHtmlNote("1 &lt; 2 &amp; 3");

        Assert.Contains("NOTE: 1 &lt; 2 &amp; 3</p>", html);
    }
}
