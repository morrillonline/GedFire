using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>PrintControls, reached through <c>SiteGenerator.Generate</c>: a family page's two print buttons and its hidden sketch.</summary>
public class PrintControlsTests
{
    static string Page() => Generate55(RegisterWriterTests.Ged).Values.Single(html => html.Contains("<title>Nathaniel Ash"));

    [Fact]
    public void AFamilyPage_HasAPrintPageAndAPrintDocumentButton()
    {
        string page = Page();

        Assert.Contains("<button type=\"button\" onclick=\"print()\">Print Page</button>", page);
        Assert.Contains(">Print Document</button>", page);
        Assert.Contains("classList.add('print-document')", page);
    }

    [Fact]
    public void TheSketch_FollowsThePagesSources_AndIsHiddenUntilPrintDocument()
    {
        string page = Page();

        Assert.True(page.IndexOf("<section class=\"register\">", StringComparison.Ordinal) >
                    page.IndexOf("<h3 class=\"sec\" id=\"sources\">", StringComparison.Ordinal));
        Assert.Contains(".register{display:none}", page);
        Assert.Contains("html.print-document .register{display:block;", page);
    }

    [Fact]
    public void TheIndexOfNames_HasNoPrintButtons() =>
        Assert.All(Generate55(RegisterWriterTests.Ged).Where(f => !IsFamilyPage(f)), f => Assert.DoesNotContain("Print Document", f.Value));
}
