using GedFire.Gen;
using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>RegisterDocument: a family's Register sketch as a self-contained document, the same sketch its page prints.</summary>
public class RegisterDocumentTests
{
    static readonly GedModel Ashes = Build55(RegisterWriterTests.Ged);

    static GedFamily Nathaniels => Ashes.Families["@F3@"];

    // The sketch, from its section to the end of the body.
    static string SketchOf(string html)
    {
        int start = html.IndexOf("<section class=\"register\">", StringComparison.Ordinal);
        return html[start..html.IndexOf("</body>", start, StringComparison.Ordinal)];
    }

    [Fact]
    public void TheDocument_HoldsExactlyTheSketchTheFamilyPagePrints()
    {
        string page = Generate(Ashes).Values.Single(html => html.Contains("<title>Nathaniel Ash"));

        string document = RegisterDocument.Write(Nathaniels, RegisterDocument.Anchor(Nathaniels)!);

        Assert.Equal(SketchOf(page), SketchOf(document));
    }

    [Fact]
    public void TheDocument_ShowsTheSketchOnScreen_AndLoadsNothingFromOutsideItself()
    {
        string document = RegisterDocument.Write(Nathaniels, RegisterDocument.Anchor(Nathaniels)!);

        Assert.StartsWith("<!DOCTYPE html>", document);
        Assert.Contains("<title>" + Nathaniels.Description() + "</title>", document);
        Assert.Contains(".register{display:block;", document);
        Assert.DoesNotContain(".register{display:none}", document);
        Assert.DoesNotContain("@media print", document);
        foreach (string outside in new[] { "<script", "print-controls", "<link", "<img", "src=", "@import", "url(" })
            Assert.DoesNotContain(outside, document);
    }

    [Fact]
    public void TheWifesSketch_IsWrittenAboutHer()
    {
        string document = RegisterDocument.Write(Nathaniels, Ashes.Individuals["@I5@"]);

        Assert.Contains("<p class=\"rg-sketch\"><span class=\"rg-name\">Mercy", document);
        Assert.Contains("She married in Andover, New Hampshire", document);
    }
}
