using GedCore.Apply;

namespace GedCore.Tests;

public class DeleteCitationPagePartOpTests : ApplyTestBase
{
    const string Page = "p. 12; raw cache cache/allen-1928.html";
    const string Part = "; raw cache cache/allen-1928.html";

    static List<string> WithBirthCitation(string page = Page)
    {
        var lines = BaseLines.ToList();
        lines.InsertRange(lines.IndexOf("2 PLAC Minnesota") + 1,
            ["2 SOUR @S00001@", $"3 PAGE {page}", "3 DATA", "4 TEXT Allen, born 1928", "3 QUAY 3", "3 NOTE The clerk wrote the year only."]);
        return lines;
    }

    static string Rewrite(string page = Page, string part = Part, string selector = "\"fact\": \"BIRT\", \"quay\": 3") =>
        $$"""
        { "items": [ { "item": 1, "ops": [
          { "op": "deleteCitationPagePart", "record": "@I00001@", {{selector}}, "source": "@S00001@", "page": "{{page}}", "part": "{{part}}" } ] } ] }
        """;

    GedRecord BirthCitation() => Assert.Single(ReadDoc().ByXref["@I00001@"].FirstChild("BIRT")!.ChildrenByTag("SOUR"));

    [Fact]
    public void ThePartIsRemoved_AndEverythingElseStays()
    {
        WriteFile(WithBirthCitation());

        var result = RunExpectSuccess(Rewrite());

        var citation = BirthCitation();
        Assert.Equal("p. 12", citation.FirstChild("PAGE")!.Value);
        Assert.Equal(["PAGE", "DATA", "QUAY", "NOTE"], citation.Children.Select(c => c.Tag));
        Assert.Equal("Allen, born 1928", citation.FirstChild("DATA")!.FirstChild("TEXT")!.Value);
        Assert.Contains(result.Log, l => l.EndsWith($"PAGE → \"p. 12\" ({Part.Length} chars removed)"));
    }

    [Theory]
    [InlineData("; raw cache other.html", "does not contain")]
    [InlineData("p. 12", "more than once")]
    [InlineData(" ", "is blank")]
    public void APartThatIsNotOnceInThePage_IsRefused(string part, string error)
    {
        WriteFile(WithBirthCitation("p. 12, p. 12"));

        var result = Run(Rewrite("p. 12, p. 12", part));

        Assert.False(result.Success);
        Assert.Contains(error, string.Join("; ", result.Errors));
    }

    [Fact]
    public void APageThatWouldBeLeftBlank_IsRefused()
    {
        WriteFile(WithBirthCitation("cache/allen.html"));

        var result = Run(Rewrite("cache/allen.html", "cache/allen.html"));

        Assert.Contains("would leave the page empty", string.Join("; ", result.Errors));
    }

    [Fact]
    public void ASelectorMatchingNoCitation_IsRefused_AndASecondRunToo()
    {
        WriteFile(WithBirthCitation());
        Assert.Contains("no citation of @S00001@", string.Join("; ", Run(Rewrite(selector: "\"fact\": \"BIRT\", \"quay\": 2")).Errors));

        RunExpectSuccess(Rewrite());

        Assert.Contains("does not contain", string.Join("; ", Run(Rewrite("p. 12")).Errors));
        Assert.Contains("no citation of @S00001@", string.Join("; ", Run(Rewrite()).Errors));
    }

    [Fact]
    public void APageOnlyRun_CountsItsPages()
    {
        WriteFile(WithBirthCitation());

        var result = Run(Rewrite(), dryRun: true);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Equal(new PageStrip(1), result.PageStrip);
        Assert.Null(result.QuotationStrip);
    }
}
