using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

/// <summary>apply_changeset's findingPaths, which mark the changeset's findings consumed, and its plan of several changesets.</summary>
public partial class ApplyChangesetToolTests : IDisposable
{
    readonly TempDocumentSessions _sessions = new();
    readonly string _dir;
    readonly string _ged;
    readonly DraftChangesetTool _drafter;
    readonly TimeProvider _clock = new FixedClock();

    sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    public ApplyChangesetToolTests()
    {
        _dir = _sessions.NewFolder();
        _drafter = new DraftChangesetTool(_sessions.Open(Ged, out _ged), new ToolGate());
    }

    public void Dispose()
    {
        _sessions.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    const string Ged = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Gladys /Giedd/
        1 SEX F
        0 @I2@ INDI
        1 NAME Hiram /Giedd/
        1 SEX M
        0 TRLR
        """;

    static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);

    static JsonElement Structured(CallToolResult result) => result.StructuredContent!.Value;

    static string Text(CallToolResult result) => Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    string Finding(string id, string anchor, string fact, string date)
    {
        string path = Path.Combine(_dir, id + ".json");
        File.WriteAllText(path, $$"""
            {
              "draft": { "id": "{{id}}", "extract": "extract of {{id}}",
                "source": { "name": "Find a Grave", "locator": "Memorial #{{id}}", "class": "derivative", "information": "primary" },
                "target": { "xref": "{{anchor}}", "card": "enrich" },
                "facts": [ { "record": "{{anchor}}", "fact": "{{fact}}", "date": "{{date}}", "place": "Rugby", "quay": 2 } ] },
              "meta": { "status": "approved" }
            }

            """);
        return path;
    }

    async Task<string> Drafted(string name, params string[] findings)
    {
        string path = Path.Combine(_dir, name);
        var result = Structured(await _drafter.HandleAsync(
            new DraftChangesetArguments(default, default, Json(findings), Json(path), default), CancellationToken.None));
        Assert.True(result.GetProperty("success").GetBoolean(), result.GetRawText());
        return path;
    }

    ApplyChangesetTool Tool(bool readOnly = false) => new(_ged, new ToolGate(), readOnly, clock: _clock);

    Task<CallToolResult> Apply(string changeset, params string[] findings) =>
        Tool().HandleAsync(new ApplyChangesetArguments(changeset, "all") { FindingPaths = Json(findings) }, CancellationToken.None);

    Task<CallToolResult> ApplyPlan(object plan, bool readOnly = false) =>
        Tool(readOnly).HandleAsync(new ApplyChangesetArguments(null, null) { Plan = Json(plan) }, CancellationToken.None);

    static List<JsonElement> Consumed(string path)
    {
        using var file = JsonDocument.Parse(File.ReadAllText(path));
        return file.RootElement.TryGetProperty("consumed", out var consumed) ? [.. consumed.EnumerateArray().Select(e => e.Clone())] : [];
    }

    // Every byte of the original survives, in order, around the one inserted run.
    static void AssertOnlyInserted(byte[] before, byte[] after)
    {
        int prefix = 0;
        while (prefix < before.Length && before[prefix] == after[prefix]) prefix++;
        int suffix = 0;
        while (suffix < before.Length - prefix && before[^(suffix + 1)] == after[^(suffix + 1)]) suffix++;
        Assert.Equal(before.Length, prefix + suffix);
    }

    // The tree as written, without the CHAN stamps of the moment it was written.
    static string WithoutStamps(string ged) => Stamp().Replace(File.ReadAllText(ged), "");

    [GeneratedRegex(@"^1 CHAN\r?\n2 DATE .*\r?\n3 TIME .*\r?\n", RegexOptions.Multiline)]
    private static partial Regex Stamp();

    [Fact]
    public async Task AnApplyWithFindingPaths_MarksEachFindingOnce_AndChangesNoOtherByte()
    {
        string f1 = Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"), f2 = Finding("F-2", "@I2@", "BIRT", "1 Jan 1900");
        string changeset = await Drafted("a.changes.json", f1, f2);
        byte[] f1Before = File.ReadAllBytes(f1), f2Before = File.ReadAllBytes(f2);

        var result = Structured(await Apply(changeset, f1, f2));

        Assert.True(result.GetProperty("success").GetBoolean(), result.GetRawText());
        Assert.Equal([f1, f2], result.GetProperty("findingsMarked").EnumerateArray().Select(p => p.GetString()));
        foreach (var (path, before) in new[] { (f1, f1Before), (f2, f2Before) })
        {
            var entry = Assert.Single(Consumed(path));
            Assert.Equal($$"""{"on":"2026-12-17","changeset":"{{changeset.Replace("\\", "\\\\")}}","report":null}""",
                JsonSerializer.Serialize(entry));
            AssertOnlyInserted(before, File.ReadAllBytes(path));
            Assert.True(FindingFileReader.ReadPath(path).IsValid);
        }
    }

    [Fact]
    public async Task AFindingThatWasOnlyCited_IsNotMarkedConsumed()
    {
        string drafted = Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"), cited = Finding("F-2", "@I2@", "BIRT", "1 Jan 1900");
        string changeset = await Drafted("a.changes.json", drafted);
        var json = JsonNode.Parse(File.ReadAllText(changeset))!;
        var entry = json["findings"]![0]!.DeepClone().AsObject();
        entry["id"] = "F-2";
        entry.Remove("item");
        entry.Remove("claims");
        json["findings"]!.AsArray().Add(entry);
        File.WriteAllText(changeset, json.ToJsonString());

        var result = Structured(await Apply(changeset, drafted, cited));

        Assert.True(result.GetProperty("success").GetBoolean(), result.GetRawText());
        Assert.Equal([drafted], result.GetProperty("findingsMarked").EnumerateArray().Select(p => p.GetString()));
        Assert.Empty(Consumed(cited));
    }

    [Fact]
    public async Task TheTreeIsWrittenAsAnApplyWithoutFindingPathsWritesIt()
    {
        string f1 = Finding("F-1", "@I1@", "DEAT", "26 Mar 2013");
        string changeset = await Drafted("a.changes.json", f1);
        string copy = Path.Combine(_dir, "copy.ged");
        File.Copy(_ged, copy);

        await Apply(changeset, f1);
        await new ApplyChangesetTool(copy, new ToolGate(), readOnly: false).HandleAsync(changeset, "all", CancellationToken.None);

        Assert.Equal(WithoutStamps(copy), WithoutStamps(_ged));
    }

    [Fact]
    public async Task FindingPathsThatDoNotMatchTheChangesetsFindings_AreRefusedBeforeAnythingIsWritten()
    {
        string f1 = Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"), f2 = Finding("F-2", "@I2@", "BIRT", "1 Jan 1900");
        string changeset = await Drafted("a.changes.json", f1);
        byte[] ged = File.ReadAllBytes(_ged), f1Before = File.ReadAllBytes(f1);

        var stranger = await Apply(changeset, f1, f2);
        string both = await Drafted("both.changes.json", f1, f2);
        var missing = await Apply(both, f1);

        Assert.True(stranger.IsError);
        Assert.Contains($"{f2} is finding F-2, which is not in the findings of {changeset}", Text(stranger));
        Assert.True(missing.IsError);
        Assert.Contains($"finding F-2 of {both} has no file in findingPaths", Text(missing));
        Assert.Equal(ged, File.ReadAllBytes(_ged));
        Assert.Equal(f1Before, File.ReadAllBytes(f1));
        Assert.Empty(Consumed(f2));
    }

    [Fact]
    public async Task AFailedApply_MarksNoFinding()
    {
        string f1 = Finding("F-1", "@I1@", "DEAT", "26 Mar 2013");
        string changeset = await Drafted("a.changes.json", f1);
        File.WriteAllText(changeset, File.ReadAllText(changeset).Replace("@I1@", "@I9@"));

        var result = Structured(await Apply(changeset, f1));

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.False(result.TryGetProperty("findingsMarked", out _));
        Assert.Empty(Consumed(f1));
    }

    [Fact]
    public async Task APlan_AppliesInOrder_WritesTheTreeOnce_WritesEachReport_AndMarksAFindingOnceForEachChangesetThatCitesIt()
    {
        string f1 = Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"), f2 = Finding("F-2", "@I2@", "BIRT", "1 Jan 1900");
        string first = await Drafted("a.changes.json", f1), second = await Drafted("b.changes.json", f1, f2);
        string reportA = Path.Combine(_dir, "a.report.json"), reportB = Path.Combine(_dir, "b.report.json");
        string copy = Path.Combine(_dir, "copy.ged");
        File.Copy(_ged, copy);

        var result = Structured(await ApplyPlan(new object[]
        {
            new { changesetPath = first, items = "all", reportPath = reportA, findingPaths = new[] { f1 } },
            new { changesetPath = second, items = "all", reportPath = reportB, findingPaths = new[] { f1, f2 } },
        }));

        Assert.True(result.GetProperty("success").GetBoolean(), result.GetRawText());
        Assert.Equal([first, second], result.GetProperty("plan").EnumerateArray().Select(e => e.GetProperty("changesetPath").GetString()));
        Assert.Equal([first, second], Consumed(f1).Select(e => e.GetProperty("changeset").GetString()));
        Assert.Equal([reportB], Consumed(f2).Select(e => e.GetProperty("report").GetString()));
        Assert.True(JsonDocument.Parse(File.ReadAllText(reportA)).RootElement.GetProperty("success").GetBoolean());
        Assert.True(JsonDocument.Parse(File.ReadAllText(reportB)).RootElement.GetProperty("success").GetBoolean());

        var sequential = new ApplyChangesetTool(copy, new ToolGate(), readOnly: false);
        await sequential.HandleAsync(first, "all", CancellationToken.None);
        await sequential.HandleAsync(second, "all", CancellationToken.None);
        Assert.Equal(WithoutStamps(copy), WithoutStamps(_ged));
    }

    [Fact]
    public async Task APlanWhoseSecondEntryFails_WritesNoTreeNoReportAndNoMark_AndNamesTheEntry()
    {
        string f1 = Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"), f2 = Finding("F-2", "@I2@", "BIRT", "1 Jan 1900");
        string first = await Drafted("a.changes.json", f1), second = await Drafted("b.changes.json", f2);
        File.WriteAllText(second, File.ReadAllText(second).Replace("@I2@", "@I9@"));
        string reportA = Path.Combine(_dir, "a.report.json");
        byte[] ged = File.ReadAllBytes(_ged);

        var result = Structured(await ApplyPlan(new object[]
        {
            new { changesetPath = first, items = "all", reportPath = reportA, findingPaths = new[] { f1 } },
            new { changesetPath = second, items = "all", findingPaths = new[] { f2 } },
        }));

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.All(result.GetProperty("errors").EnumerateArray(), e => Assert.StartsWith($"plan[1] {second}: ", e.GetString()));
        Assert.Equal(ged, File.ReadAllBytes(_ged));
        Assert.False(File.Exists(reportA));
        Assert.Empty(Consumed(f1));
    }

    [Fact]
    public async Task APlan_IsRefusedUnderReadOnly_AndBesideAChangesetPath()
    {
        string first = await Drafted("a.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"));
        object plan = new[] { new { changesetPath = first, items = "all" } };

        var readOnly = await ApplyPlan(plan, readOnly: true);
        var both = await Tool().HandleAsync(new ApplyChangesetArguments(first, "all") { Plan = Json(plan) }, CancellationToken.None);

        Assert.Contains("--read-only", Text(readOnly));
        Assert.Equal("give changesetPath and items, or plan, not both.", Text(both));
    }
}
