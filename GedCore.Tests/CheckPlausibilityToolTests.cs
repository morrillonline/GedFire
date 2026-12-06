using System.Text.Json;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

/// <summary>check_plausibility's findingPaths: the finding files its evidence checks read.</summary>
public class CheckPlausibilityToolTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("gedfire-plausibility-tests-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    const string Ged = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME John /Smith/
        1 SEX M
        0 @S1@ SOUR
        1 TITL Fictional County Census
        0 TRLR
        """;

    // A birth from an 1880 census entry, graded QUAY 2 as though the census were a birth record.
    const string Changeset = """
        { "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateVital", "record": "@I1@", "fact": "BIRT", "date": "ABT 1850",
            "citations": [ { "source": "@S1@", "page": "p. 1", "dataText": "Smith, John, 30", "quay": 2, "findings": ["F-1"] } ] } ] } ],
          "findings": [ { "id": "F-1", "item": 1 } ] }
        """;

    static string FindingFile(string id) => $$"""
        { "draft": { "id": "{{id}}", "extract": "Smith, John, 30",
            "source": { "name": "Fictional County Census", "locator": "p. 1", "class": "derivative", "information": "secondary" },
            "target": { "xref": "@I1@", "card": "enrich-birth", "name": "John Smith" },
            "facts": [ { "record": "@I1@", "fact": "BIRT", "date": "ABT 1850", "quay": 1 } ] },
          "record": { "persons": [ { "name": "John Smith", "xref": "@I1@", "age": 30 } ], "event": { "date": "1880", "type": "census" } } }
        """;

    string Write(string name, string text)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    async Task<JsonElement> Run(string? findingPath)
    {
        var tool = new CheckPlausibilityTool(Write("tree.ged", Ged), new ToolGate());
        var paths = findingPath is null ? default : JsonDocument.Parse(JsonSerializer.Serialize(new[] { findingPath })).RootElement.Clone();
        CallToolResult result = await tool.HandleAsync(Write("changes.json", Changeset), "all", default, paths, CancellationToken.None);
        Assert.NotEqual(true, result.IsError);
        return result.StructuredContent!.Value;
    }

    static IEnumerable<(string Code, string Severity)> Diagnostics(JsonElement result) =>
        result.GetProperty("diagnostics").EnumerateArray().Select(d => (d.GetProperty("code").GetString()!, d.GetProperty("severity").GetString()!));

    [Fact]
    public async Task WithTheFindingFile_TheCitationIsReadAgainstItsRecord()
    {
        var result = await Run(Write("F-1.json", FindingFile("F-1")));

        Assert.True(result.GetProperty("success").GetBoolean());
        Assert.Contains(("GEN511", "Warning"), Diagnostics(result));
        Assert.DoesNotContain(Diagnostics(result), d => d.Code is "GEN500" or "GEN501");
    }

    [Fact]
    public async Task WithoutFindingPaths_TheChecksAreLimited()
    {
        var result = await Run(null);

        Assert.Contains(("GEN500", "Info"), Diagnostics(result));
        Assert.DoesNotContain(Diagnostics(result), d => d.Code == "GEN511");
    }

    [Fact]
    public async Task AFindingTheCitationNamesButNoFileHolds_IsWarned()
    {
        var result = await Run(Write("F-2.json", FindingFile("F-2")));

        Assert.Contains(("GEN501", "Warning"), Diagnostics(result));
    }

    [Fact]
    public async Task AFindingFileThatCannotBeRead_IsTheCallsError()
    {
        var tool = new CheckPlausibilityTool(Write("tree.ged", Ged), new ToolGate());
        var paths = JsonDocument.Parse(JsonSerializer.Serialize(new[] { Path.Combine(_dir, "missing.json") })).RootElement.Clone();

        var result = await tool.HandleAsync(Write("changes.json", Changeset), "all", default, paths, CancellationToken.None);

        Assert.True(result.IsError);
    }
}
