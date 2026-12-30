using GedCore.Apply;

namespace GedCore.Tests;

/// <summary>A citation's url and urlTitle, written as its link to a media object.</summary>
public class CitationLinkTests : ApplyTestBase
{
    const string Url = "https://example.org/rolls/19";

    static string Cite(string fields) => $$"""
        { "items": [ { "item": 1, "ops": [
          { "op": "createOrUpdateCitation", "record": "@I00001@", "fact": "BIRT",
            "citations": [ { "source": "@S00001@", {{fields}} } ] } ] } ] }
        """;

    static readonly string Linked = Cite($"\"page\": \"19\", \"url\": \"{Url}\", \"urlTitle\": \"Return of Vale\"");

    void WriteCited(string page)
    {
        var lines = BaseLines.ToList();
        lines.InsertRange(lines.IndexOf("2 PLAC Minnesota") + 1, ["2 SOUR @S00001@", $"3 PAGE {page}"]);
        WriteFile(lines);
    }

    GedRecord Citation() => Assert.Single(ReadDoc().ByXref["@I00001@"].FirstChild("BIRT")!.ChildrenByTag("SOUR"));

    IReadOnlyList<GedRecord> Media() => [.. ReadDoc().Records.Where(r => r.Tag == "OBJE")];

    [Fact]
    public void AUrlAndItsTitle_AreWrittenAsTheCitationsMediaLink()
    {
        WriteCited("19");

        RunExpectSuccess(Linked);

        var media = Assert.Single(Media());
        Assert.Equal(media.Xref, Citation().FirstChild("OBJE")!.Value);
        var file = media.FirstChild("FILE")!;
        Assert.Equal((Url, "text/html", "Return of Vale"), (file.Value, file.FirstChild("FORM")!.Value, file.FirstChild("TITL")!.Value));
    }

    [Fact]
    public void ReplacingAPage_SplitsItIntoLocationAndLink()
    {
        string held = $"19, Return of Vale ({Url})";
        WriteCited(held);

        RunExpectSuccess(Cite($"\"page\": \"19\", \"replacesPage\": \"{held}\", \"url\": \"{Url}\""));

        Assert.Equal("19", Citation().FirstChild("PAGE")!.Value);
        Assert.Equal(Assert.Single(Media()).Xref, Citation().FirstChild("OBJE")!.Value);
    }

    [Fact]
    public void TheSameLinkAgain_ChangesNothing()
    {
        WriteCited("19");
        RunExpectSuccess(Linked);
        byte[] before = ReadBytes();

        RunExpectSuccess(Linked);

        Assert.Equal(before, ReadBytes());
    }

    [Fact]
    public void AnotherUrl_ReplacesTheLink_AndDropsTheUnusedMedia()
    {
        WriteCited("19");
        RunExpectSuccess(Linked);

        RunExpectSuccess(Cite("\"page\": \"19\", \"url\": \"https://example.org/rolls/20\""));

        var media = Assert.Single(Media());
        Assert.Equal("https://example.org/rolls/20", media.FirstChild("FILE")!.Value);
        Assert.Equal(media.Xref, Assert.Single(Citation().ChildrenByTag("OBJE")).Value);
    }

    [Fact]
    public void ANewTitleForAHeldLink_IsLogged()
    {
        WriteCited("19");
        RunExpectSuccess(Linked);

        var result = RunExpectSuccess(Cite($"\"page\": \"19\", \"url\": \"{Url}\", \"urlTitle\": \"Vale return\""));

        Assert.Contains(result.Log, l => l.Contains("'Return of Vale' → 'Vale return', for every citation of it"));
    }

    [Theory]
    [InlineData("\"page\": \"19\", \"url\": \"\"")]
    [InlineData("\"page\": \"20\", \"replacesPage\": \"19\", \"url\": \"\"")]
    public void AnEmptyUrl_RemovesTheLinkAndItsMedia(string fields)
    {
        WriteCited("19");
        RunExpectSuccess(Linked);

        RunExpectSuccess(Cite(fields));

        Assert.Null(Citation().FirstChild("OBJE"));
        Assert.Empty(Media());
    }

    [Fact]
    public void DeletingTheCitation_DropsItsMedia()
    {
        WriteCited("19");
        RunExpectSuccess(Linked);

        RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deleteCitation", "record": "@I00001@", "fact": "BIRT", "source": "@S00001@" } ] } ] }
            """);

        Assert.Empty(Media());
    }

    [Theory]
    [InlineData("\"url\": \"ftp://example.org/a\"", "http or https")]
    [InlineData("\"url\": \"https://example.org/a b\"", "http or https")]
    [InlineData("\"urlTitle\": \"Return\"", "give the url too")]
    public void ALinkThatIsNotAWebAddress_IsRefused(string fields, string error)
    {
        WriteCited("19");

        var result = Run(Cite("\"page\": \"19\", " + fields));

        Assert.Contains(error, string.Join("; ", result.Errors));
    }
}
