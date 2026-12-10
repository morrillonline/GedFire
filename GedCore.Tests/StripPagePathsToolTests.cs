using System.Text;
using System.Text.Json;
using GedCore.Policy;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

public class StripPagePathsToolTests : IDisposable
{
    internal const string Ged = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Ezra /Quillfeather/
        1 BURI
        2 DATE 2 MAR 1877
        2 SOUR @S1@
        3 PAGE Burials, p. 14; raw cache lake/raw/fg/123.html
        3 QUAY 3
        2 SOUR @S1@
        3 PAGE lake/raw/fg/124.html
        0 @S1@ SOUR
        1 TITL Fictional County Register
        0 TRLR
        """;

    internal const string PolicyJson = """{ "bannedPatterns": ["\\blake[\\\\/]raw[\\\\/]"] }""";

    static readonly ChangesetPolicy Policy = ChangesetPolicy.Load(new MemoryStream(Encoding.UTF8.GetBytes(PolicyJson)));

    readonly string _dir = Directory.CreateTempSubdirectory("gedfire-strip-page-paths-tests-").FullName;
    readonly string _ged;

    public StripPagePathsToolTests()
    {
        _ged = Path.Combine(_dir, "family.ged");
        File.WriteAllText(_ged, Ged.ReplaceLineEndings("\n") + "\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    Task<CallToolResult> Call(string outPath, ChangesetPolicy? policy, string? reportPath = null) =>
        new StripPagePathsTool(_ged, new ToolGate(), policy).HandleAsync(new StripPagePathsArguments(
            JsonSerializer.SerializeToElement(outPath),
            reportPath is null ? default : JsonSerializer.SerializeToElement(reportPath)), CancellationToken.None);

    [Fact]
    public async Task TheChangesetRewritesThePage_AndValidationReportsItPageOnly()
    {
        string outPath = Path.Combine(_dir, "pages.json");

        var result = await Call(outPath, Policy);

        Assert.False(result.IsError, ((TextContentBlock)result.Content[0]).Text);
        var content = result.StructuredContent!.Value;
        Assert.Equal((1, 1), (content.GetProperty("items").GetInt32(), content.GetProperty("rewritten").GetInt32()));
        Assert.Equal(1, content.GetProperty("leftAlone").GetProperty("the whole page is banned").GetInt32());
        Assert.Equal("Burials, p. 14", content.GetProperty("report").GetProperty("rewritten")[0].GetProperty("newPage").GetString());

        var validated = (await new ValidateChangesetTool(_ged, new ToolGate(), Policy).HandleAsync(outPath, "1", CancellationToken.None))
            .StructuredContent!.Value;
        Assert.True(validated.GetProperty("success").GetBoolean(), validated.ToString());
        Assert.Equal((true, 1), (validated.GetProperty("pageOnly").GetBoolean(), validated.GetProperty("pagesChanged").GetInt32()));
    }

    [Fact]
    public async Task WithoutAPolicyOfBannedPatterns_TheToolRefuses_AndWritesNothing()
    {
        string outPath = Path.Combine(_dir, "pages.json");

        var result = await Call(outPath, null);

        Assert.True(result.IsError);
        Assert.Contains("--policy", ((TextContentBlock)result.Content[0]).Text);
        Assert.False(File.Exists(outPath));
    }

    [Fact]
    public async Task WithAReportPath_TheReportIsWrittenThereAndLeftOutOfTheResponse()
    {
        string reportPath = Path.Combine(_dir, "report.json");

        var result = await Call(Path.Combine(_dir, "pages.json"), Policy, reportPath);

        Assert.False(result.StructuredContent!.Value.TryGetProperty("report", out _));
        using var report = JsonDocument.Parse(File.ReadAllText(reportPath));
        Assert.Equal("; raw cache lake/raw/fg/123.html",
            report.RootElement.GetProperty("report").GetProperty("rewritten")[0].GetProperty("part").GetString());
    }
}
