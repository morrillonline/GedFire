using System.Text.Json;
using GedCore.Apply;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

public class StripFindingQuotationsToolTests : IDisposable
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
        3 PAGE Burials, p. 14
        3 DATA
        4 TEXT Ezra Quillfeather, buried 2 Mar 1877
        3 QUAY 3
        2 SOUR @S2@
        3 PAGE Notebook 2
        3 DATA
        4 TEXT Grandmother remembered the snow at his burial.
        0 @S1@ SOUR
        1 TITL Fictional County Register
        0 @S2@ SOUR
        1 TITL Personal note
        0 TRLR
        """;

    internal const string FindingFile = """
        {
          "draft": {
            "id": "F-104",
            "extract": "Ezra Quillfeather, buried 2 Mar 1877 at Larkspur.",
            "source": { "name": "Fictional County Register", "locator": "Burials, p. 14", "class": "original", "information": "primary" },
            "target": { "xref": "@I1@", "card": "enrich-death" },
            "facts": [ { "record": "@I1@", "fact": "BURI", "date": "2 MAR 1877", "quay": 3 } ]
          }
        }
        """;

    readonly string _dir = Directory.CreateTempSubdirectory("gedfire-strip-quotations-tests-").FullName;
    readonly string _ged;
    readonly string _findings;

    public StripFindingQuotationsToolTests()
    {
        _ged = Path.Combine(_dir, "family.ged");
        File.WriteAllText(_ged, Ged.ReplaceLineEndings("\n") + "\n");
        _findings = Directory.CreateDirectory(Path.Combine(_dir, "findings", "wave-1")).FullName;
        File.WriteAllText(Path.Combine(_findings, "F-104.json"), FindingFile);
        File.WriteAllText(Path.Combine(_findings, "notes.json"), """{ "meta": { "about": "not a finding" } }""");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    Task<CallToolResult> Call(string outPath, string? reportPath = null, int? minLength = null, bool overwrite = false) =>
        new StripFindingQuotationsTool(_ged, new ToolGate()).HandleAsync(new StripFindingQuotationsArguments(
            JsonSerializer.SerializeToElement(Path.Combine(_dir, "findings")), JsonSerializer.SerializeToElement(outPath),
            reportPath is null ? default : JsonSerializer.SerializeToElement(reportPath),
            minLength is null ? default : JsonSerializer.SerializeToElement(minLength.Value),
            overwrite ? JsonSerializer.SerializeToElement(true) : default), CancellationToken.None);

    [Fact]
    public async Task TheChangesetStripsTheFindingsQuotation_AndTheResultCountsWhatWasLeftAlone()
    {
        string outPath = Path.Combine(_dir, "strip.json");

        var result = await Call(outPath);

        Assert.False(result.IsError, ((TextContentBlock)result.Content[0]).Text);
        var content = result.StructuredContent!.Value;
        Assert.Equal((1, 1, "Ezra Quillfeather, buried 2 Mar 1877".Length),
            (content.GetProperty("items").GetInt32(), content.GetProperty("stripped").GetInt32(), content.GetProperty("characters").GetInt32()));
        Assert.Equal(1, content.GetProperty("leftAlone").GetProperty("no finding").GetInt32());
        Assert.Equal(1, content.GetProperty("findingFiles").GetInt32());
        Assert.Single(content.GetProperty("unreadFindingFiles").EnumerateArray());
        Assert.Equal("F-104", content.GetProperty("report").GetProperty("stripped")[0].GetProperty("findings")[0].GetString());

        var validated = ChangesetApplier.Run(_ged, Changeset.LoadFile(outPath), [1], dryRun: true);
        Assert.True(validated.Success, string.Join("; ", validated.Errors));
        Assert.NotNull(validated.QuotationStrip);
    }

    [Fact]
    public async Task WithAReportPath_TheReportIsWrittenThereAndLeftOutOfTheResponse()
    {
        string reportPath = Path.Combine(_dir, "report.json");

        var result = await Call(Path.Combine(_dir, "strip.json"), reportPath);

        Assert.False(result.StructuredContent!.Value.TryGetProperty("report", out _));
        using var report = JsonDocument.Parse(File.ReadAllText(reportPath));
        Assert.Equal("no finding", report.RootElement.GetProperty("report").GetProperty("leftAlone")[0].GetProperty("reason").GetString());
    }

    [Fact]
    public async Task AnExistingOutPath_IsRefusedUnlessOverwriteIsTrue()
    {
        string outPath = Path.Combine(_dir, "strip.json");
        File.WriteAllText(outPath, "{}");

        Assert.Contains("already exists", ((TextContentBlock)(await Call(outPath)).Content[0]).Text);
        Assert.False((await Call(outPath, overwrite: true)).IsError);
    }

    [Fact]
    public async Task TheGedcomItself_IsRefusedAsTheOutPath_AndLeftUntouched()
    {
        byte[] before = File.ReadAllBytes(_ged);

        var result = await Call(_ged, overwrite: true);

        Assert.True(result.IsError);
        Assert.Contains("is the GEDCOM file itself", ((TextContentBlock)result.Content[0]).Text);
        Assert.Equal(before, File.ReadAllBytes(_ged));
    }
}
