using System.Security.Cryptography;
using System.Text.Json;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

/// <summary>draft_changeset with outFolder: one changeset per person, and its check of each changeset drafted.</summary>
public class DraftChangesetPerPersonTests : IDisposable
{
    readonly TempDocumentSessions _sessions = new();
    readonly string _dir = Directory.CreateTempSubdirectory("gedfire-per-person-tests-").FullName;
    readonly string _out;

    public DraftChangesetPerPersonTests()
    {
        _out = Path.Combine(_dir, "out");
        Directory.CreateDirectory(_out);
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
        1 NOTE She kept the mill at Rugby.
        0 @I2@ INDI
        1 NAME Hiram /Giedd/
        1 SEX M
        1 NOTE He farmed at Rugby.
        0 TRLR
        """;

    DraftChangesetTool Tool() => new(_sessions.Open(Ged), new ToolGate());

    static JsonElement Arg(string json) => JsonDocument.Parse(json).RootElement.Clone();

    static JsonElement Text(string value) => JsonSerializer.SerializeToElement(value);

    static JsonElement Structured(CallToolResult result) => result.StructuredContent!.Value;

    string Write(string id, string draft, string rest = "") =>
        WriteFile($"{id}.json", $$"""
            { "draft": { "id": "{{id}}", {{draft}} }{{rest}}, "meta": { "status": "new" } }
            """);

    string WriteFile(string name, string content)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, content);
        return path;
    }

    static string Argument(string difficulty) =>
        $$""", "verdict": "match", "argument": { "anchors": [ "The only one of the name in Rugby." ], "identity": "Surveyed.", "difficulty": "{{difficulty}}" }""";

    string Death() => Write("F-1", """
        "extract": "Gladys Giedd died 26 March 2013 at Rugby.",
        "source": { "name": "Fictional Rugby Burials", "locator": "p. 1", "class": "derivative", "information": "primary" },
        "target": { "xref": "@I1@", "card": "enrich-death" },
        "facts": [ { "record": "@I1@", "fact": "DEAT", "date": "26 MAR 2013", "place": "Rugby", "quay": 2 } ]
        """, Argument("medium"));

    string Unready() => Write("F-2", """
        "extract": "Gladys Giedd was living at Rugby in 1950.",
        "source": { "name": "Fictional Rugby Directory", "locator": "p. 2", "class": "derivative", "information": "primary" },
        "target": { "xref": "@I1@", "card": "enrich-life" },
        "facts": [ { "record": "@I1@", "fact": "RESI", "date": "1950", "place": "Rugby", "quay": 2 } ]
        """, """, "draftGaps": [ "needsSex: Mary" ]""");

    string Residence() => Write("F-3", """
        "extract": "Hiram Giedd was living at Rugby in 1940.",
        "source": { "name": "Fictional Rugby Directory", "locator": "p. 3", "class": "derivative", "information": "primary" },
        "target": { "xref": "@I2@", "card": "enrich-life" },
        "facts": [ { "record": "@I2@", "fact": "RESI", "date": "1940", "place": "Rugby", "quay": 2 } ]
        """, Argument("high"));

    string Biography() => Write("F-4", """
        "purpose": "biography", "extract": "Hiram Giedd kept the Rugby post office for thirty years.",
        "source": { "name": "Fictional Rugby History", "locator": "p. 41", "class": "authored", "information": "secondary" },
        "target": { "xref": "@I2@", "card": "Biography" }
        """);

    const string HiramsNotes = """[ { "record": "@I2@", "text": "He kept the Rugby post office for thirty years.", "cites": [ { "finding": "F-4", "quay": 1 } ] } ]""";

    Task<CallToolResult> Draft(string[] paths, string? notes = null, bool overwrite = false, Func<DraftChangesetArguments, DraftChangesetArguments>? with = null)
    {
        var arguments = new DraftChangesetArguments(default, default, Arg(JsonSerializer.Serialize(paths)), default, overwrite ? Arg("true") : default)
        {
            OutFolder = Text(_out),
            Notes = notes is null ? default : Arg(notes),
        };
        return Tool().HandleAsync(with?.Invoke(arguments) ?? arguments, CancellationToken.None);
    }

    static List<string> Details(JsonElement decisions) => [.. decisions.EnumerateArray().Select(d => d.GetProperty("detail").GetString()!)];

    [Fact]
    public async Task TheFindingsOfTwoPeople_AreWrittenAsTwoChangesets_AndTheUnreadyFindingAndTheBiographyOwedAreDecisions()
    {
        var result = Structured(await Draft([Death(), Unready(), Residence(), Biography()]));

        Assert.True(result.GetProperty("success").GetBoolean(), result.GetRawText());
        var changesets = result.GetProperty("changesets").EnumerateArray().ToList();
        Assert.Equal(
            [(1, "@I1@", "Gladys Giedd", Path.Combine(_out, "I1.changes.json")), (2, "@I2@", "Hiram Giedd", Path.Combine(_out, "I2.changes.json"))],
            changesets.Select(c => (c.GetProperty("number").GetInt32(), c.GetProperty("target").GetString()!, c.GetProperty("name").GetString()!, c.GetProperty("path").GetString()!)));
        Assert.All(changesets, c => Assert.True(File.Exists(c.GetProperty("path").GetString())));
        Assert.Equal(["medium", "high"], changesets.Select(c => c.GetProperty("difficulty").GetString()));
        Assert.Equal(["enrich-death"], changesets[0].GetProperty("cards").EnumerateArray().Select(c => c.GetString()));
        Assert.Equal(["enrich-life", "Biography"], changesets[1].GetProperty("cards").EnumerateArray().Select(c => c.GetString()));

        Assert.StartsWith("not ready: F-2 is left out of the draft: draftGaps: needsSex: Mary", Assert.Single(Details(result.GetProperty("decisions"))));
        Assert.StartsWith("biography owed: no note cites 1 biography finding on Hiram Giedd (@I2@)", Assert.Single(Details(changesets[1].GetProperty("decisions"))));
        Assert.Empty(changesets[0].GetProperty("decisions").EnumerateArray());

        var brief = Assert.Single(result.GetProperty("briefs").EnumerateArray());
        Assert.Equal("@I2@", brief.GetProperty("record").GetString());
        Assert.Equal("F-4", Assert.Single(brief.GetProperty("findings").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(["He farmed at Rugby."], brief.GetProperty("heldNotes").EnumerateArray().Select(n => n.GetString()));

        string gladys = File.ReadAllText(Path.Combine(_out, "I1.changes.json"));
        Assert.Contains("\"DEAT\"", gladys);
        Assert.DoesNotContain("RESI", gladys);
        Assert.DoesNotContain("createOrUpdateNote", File.ReadAllText(Path.Combine(_out, "I2.changes.json")));
    }

    [Fact]
    public async Task TheSameCallWithThePersonsNotesAdded_OwesNoBiography_AndDraftsTheNote()
    {
        string[] paths = [Death(), Unready(), Residence(), Biography()];
        await Draft(paths);

        var result = Structured(await Draft(paths, HiramsNotes, overwrite: true));

        Assert.True(result.GetProperty("success").GetBoolean(), result.GetRawText());
        Assert.Empty(result.GetProperty("briefs").EnumerateArray());
        Assert.DoesNotContain(result.GetProperty("changesets").EnumerateArray().SelectMany(c => Details(c.GetProperty("decisions"))), d => d.StartsWith("biography owed"));
        Assert.Contains("He kept the Rugby post office for thirty years.", File.ReadAllText(Path.Combine(_out, "I2.changes.json")));
    }

    [Fact]
    public async Task APersonWhoseOnlyFindingIsABiographyOwed_GetsABriefAndADecision_AndNoChangeset()
    {
        var result = Structured(await Draft([Death(), Biography()]));

        Assert.Equal(["@I1@"], result.GetProperty("changesets").EnumerateArray().Select(c => c.GetProperty("target").GetString()));
        Assert.StartsWith("biography owed", Assert.Single(Details(result.GetProperty("decisions"))));
        Assert.Equal("@I2@", Assert.Single(result.GetProperty("briefs").EnumerateArray()).GetProperty("record").GetString());
        Assert.False(File.Exists(Path.Combine(_out, "I2.changes.json")));
    }

    [Fact]
    public async Task AFileThatExists_RefusesTheCallAndWritesNoChangeset_UnlessOverwriteIsTrue()
    {
        string[] paths = [Death(), Residence()];
        string held = Path.Combine(_out, "I2.changes.json");
        File.WriteAllText(held, "keep me");

        var refused = Structured(await Draft(paths));
        var replaced = Structured(await Draft(paths, overwrite: true));

        Assert.False(refused.GetProperty("success").GetBoolean());
        Assert.Equal($"{held} already exists; pass overwrite: true to replace it.", Assert.Single(refused.GetProperty("errors").EnumerateArray()).GetString());
        Assert.All(refused.GetProperty("changesets").EnumerateArray(), c => Assert.Equal(JsonValueKind.Null, c.GetProperty("path").ValueKind));
        Assert.True(replaced.GetProperty("success").GetBoolean(), replaced.GetRawText());
        Assert.Contains("\"RESI\"", File.ReadAllText(held));
    }

    [Fact]
    public async Task OutPrefix_StartsEachFileName_AndInlineFindingsAreSortedByPersonToo()
    {
        const string findings = """
            [ { "id": "F-8", "extract": "Hiram Giedd was living at Rugby in 1940.",
                "source": { "name": "Fictional Rugby Directory", "locator": "p. 3", "class": "derivative", "information": "primary" },
                "target": { "xref": "@I2@" }, "facts": [ { "record": "@I2@", "fact": "RESI", "date": "1940", "place": "Rugby", "quay": 2 } ] },
              { "id": "F-9", "extract": "x", "source": { "name": "S", "class": "derivative", "information": "primary" }, "target": { "xref": "@I1@" },
                "facts": [ { "record": "@I1@", "fact": "RESI", "date": "1950", "quay": 9 } ] } ]
            """;

        var result = Structured(await Tool().HandleAsync(
            new DraftChangesetArguments(Arg(findings), default, default, default, default) { OutFolder = Text(_out), OutPrefix = Text("W9-giedd") }, CancellationToken.None));

        var changeset = Assert.Single(result.GetProperty("changesets").EnumerateArray());
        Assert.Equal(Path.Combine(_out, "W9-giedd.I2.changes.json"), changeset.GetProperty("path").GetString());
        Assert.StartsWith("not ready: F-9 is left out of the draft: findings[1].facts[0].quay", Assert.Single(Details(result.GetProperty("decisions"))));
    }

    [Fact]
    public async Task ABadRequest_IsRefusedNamingTheArgument()
    {
        string death = Death();
        const string media = """[ { "xref": "@NewM1@", "files": [ { "path": "https://example.org/a.jpg", "mediaType": "image/jpeg" } ] } ]""";

        var both = await Draft([death], with: a => a with { OutPath = Text(Path.Combine(_dir, "one.json")) });
        var missing = await Draft([death], with: a => a with { OutFolder = Text(Path.Combine(_dir, "nope")) });
        var prefixAlone = await Draft([death], with: a => a with { OutFolder = default, OutPrefix = Text("p") });
        var withMedia = await Draft([death], with: a => a with { Media = Arg(media) });
        var cardsUnchecked = await Draft([death], with: a => a with { Cards = Arg("""[ { "xref": "@I1@", "class": "biography", "points": 1 } ]""") });

        Assert.All(new[] { both, missing, prefixAlone, withMedia, cardsUnchecked }, r => Assert.True(r.IsError));
        Assert.Contains("give outPath, for one changeset file, or outFolder", Message(both));
        Assert.Contains("does not exist", Message(missing));
        Assert.Contains("outPrefix names the files outFolder writes", Message(prefixAlone));
        Assert.Contains("draft media with outPath", Message(withMedia));
        Assert.Contains("cards and cardsPath need check: true", Message(cardsUnchecked));
        Assert.Empty(Directory.GetFiles(_out));
    }

    static string Message(CallToolResult result) => Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    // ---- check ----

    /// <summary>A death certificate read for Hiram's birth: a record made 75 years after it, graded as high as the source allows.</summary>
    string LaterRecord() => Write("F-5", """
        "extract": "Hiram Giedd, born 1 January 1900, died 5 May 1975 at Rugby.",
        "source": { "name": "Fictional Rugby Death Certificates", "locator": "no. 12", "class": "original", "information": "primary" },
        "target": { "xref": "@I2@", "card": "enrich-birth" },
        "facts": [ { "record": "@I2@", "fact": "BIRT", "date": "1 JAN 1900", "quay": 3 } ]
        """, """, "record": { "persons": [ { "role": "deceased", "name": "Hiram Giedd", "xref": "@I2@" } ], "event": { "date": "5 MAY 1975", "type": "death" } }""");

    const string BirthCard = """[ { "xref": "@I2@", "class": "enrich-person", "gap": "enrich-birth", "points": 7 } ]""";

    string DeadEnd() => WriteFile("F-dead.json", DeadEndFixture.File(target: "@I2@", source: "Fictional Rugby Births"));

    [Fact]
    public async Task ADeadEnd_ScoresNothing_SoThePointsPreviewIsTheSameWithOrWithoutIt()
    {
        string finding = LaterRecord();
        var alone = Structured(await Draft([finding], with: a => a with { Check = Arg("true"), Cards = Arg(BirthCard) }));
        var withDeadEnd = Structured(await Draft([finding, DeadEnd()], overwrite: true, with: a => a with { Check = Arg("true"), Cards = Arg(BirthCard) }));

        static string Preview(JsonElement result) =>
            Assert.Single(result.GetProperty("changesets").EnumerateArray()).GetProperty("check").GetProperty("pointsPreview").GetRawText();
        Assert.True(withDeadEnd.GetProperty("success").GetBoolean(), withDeadEnd.GetRawText());
        Assert.Equal(Preview(alone), Preview(withDeadEnd));
    }

    [Fact]
    public async Task WithOutFolder_ADeadEnd_IsADeadEndDecision_NotAFindingSetAside()
    {
        var result = Structured(await Draft([LaterRecord(), DeadEnd()]));

        Assert.True(result.GetProperty("success").GetBoolean(), result.GetRawText());
        var decision = Assert.Single(result.GetProperty("decisions").EnumerateArray());
        Assert.Equal("dead-end", decision.GetProperty("kind").GetString());
        Assert.Equal(["F-dead"], decision.GetProperty("findings").EnumerateArray().Select(f => f.GetString()));
    }

    [Fact]
    public async Task OneCallWithCheck_WritesTheChangeset_AndReturnsItsPlausibilityWarningTheCardsItClosesAndTheHashes()
    {
        string finding = LaterRecord();
        string outPath = Path.Combine(_dir, "hiram.changes.json");

        var result = Structured(await Tool().HandleAsync(
            new DraftChangesetArguments(default, default, Arg(JsonSerializer.Serialize(new[] { finding })), Text(outPath), default)
            {
                Check = Arg("true"),
                Cards = Arg(BirthCard),
            }, CancellationToken.None));

        Assert.True(result.GetProperty("success").GetBoolean(), result.GetRawText());
        Assert.Equal(outPath, result.GetProperty("writtenTo").GetString());
        var changeset = Assert.Single(result.GetProperty("changesets").EnumerateArray());
        Assert.Equal("@I2@", changeset.GetProperty("target").GetString());
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(outPath))), changeset.GetProperty("sha256").GetString());
        var hashed = Assert.Single(changeset.GetProperty("findings").EnumerateArray());
        Assert.Equal(("F-5", finding, FindingDraftHash.OfFile(File.ReadAllBytes(finding))),
            (hashed.GetProperty("id").GetString(), hashed.GetProperty("file").GetString(), hashed.GetProperty("sha256").GetString()));

        var check = changeset.GetProperty("check");
        Assert.True(check.GetProperty("valid").GetBoolean());
        Assert.Empty(check.GetProperty("errors").EnumerateArray());
        var warning = Assert.Single(check.GetProperty("plausibility").EnumerateArray(), d => d.GetProperty("code").GetString() == "GEN511");
        Assert.Equal("Warning", warning.GetProperty("severity").GetString());
        Assert.Equal("@I2@|enrich-person|enrich-birth", Assert.Single(check.GetProperty("pointsPreview").GetProperty("closed").EnumerateArray()).GetProperty("cardKey").GetString());
    }

    [Fact]
    public async Task WithOutFolder_EachChangesetIsCheckedAgainstItsOwnPersonsCards_AndACardForNoChangesetIsADecision()
    {
        const string cards = """
            [ { "xref": "@I2@", "class": "enrich-person", "gap": "enrich-birth", "points": 7 },
              { "xref": "@I1@", "class": "enrich-person", "gap": "enrich-death", "points": 5 },
              { "xref": "@I9@", "class": "biography", "points": 3 } ]
            """;

        var result = Structured(await Draft([Death(), LaterRecord()], with: a => a with { Check = Arg("true"), Cards = Arg(cards) }));

        Assert.True(result.GetProperty("success").GetBoolean(), result.GetRawText());
        var changesets = result.GetProperty("changesets").EnumerateArray().ToList();
        Assert.Equal(
            ["@I1@|enrich-person|enrich-death", "@I2@|enrich-person|enrich-birth"],
            changesets.Select(c => Assert.Single(c.GetProperty("check").GetProperty("pointsPreview").GetProperty("closed").EnumerateArray()).GetProperty("cardKey").GetString()));
        Assert.DoesNotContain(changesets[0].GetProperty("check").GetProperty("plausibility").EnumerateArray(), d => d.GetProperty("code").GetString() == "GEN511");
        Assert.Equal("card @I9@|biography is dealt for @I9@, the person of no changeset drafted here, so it was not priced",
            Assert.Single(Details(result.GetProperty("decisions"))));
    }

    [Fact]
    public async Task WithoutCheck_AWrittenChangesetStillReportsItsHashes_AndAnUnwrittenOneReportsNoChangesets()
    {
        string finding = LaterRecord();
        string outPath = Path.Combine(_dir, "hiram.changes.json");
        string paths = JsonSerializer.Serialize(new[] { finding });

        var written = Structured(await Tool().HandleAsync(new DraftChangesetArguments(default, default, Arg(paths), Text(outPath), default), CancellationToken.None));
        var returned = Structured(await Tool().HandleAsync(new DraftChangesetArguments(default, default, Arg(paths), default, default), CancellationToken.None));

        var changeset = Assert.Single(written.GetProperty("changesets").EnumerateArray());
        Assert.False(changeset.TryGetProperty("check", out _));
        Assert.Equal("F-5", Assert.Single(changeset.GetProperty("findings").EnumerateArray()).GetProperty("id").GetString());
        Assert.False(returned.TryGetProperty("changesets", out _));
    }

    [Fact]
    public async Task TheReportOfAPerPersonDraft_HoldsEveryDecision_AndValidatesAgainstTheDraftReportSchema()
    {
        string report = Path.Combine(_dir, "report.json");

        var result = Structured(await Draft([Death(), Residence(), Biography()], with: a => a with { ReportPath = Text(report), Check = Arg("true") }));

        Assert.Equal(report, result.GetProperty("reportWrittenTo").GetString());
        using var saved = JsonDocument.Parse(File.ReadAllText(report));
        Assert.True(SchemaCatalogTests.Compile(GedFire.Schemas.SchemaCatalog.DraftReport).Evaluate(saved.RootElement).IsValid);
        int Decisions(JsonElement root) => root.GetProperty("changesets").EnumerateArray().Sum(c => c.GetProperty("decisions").GetArrayLength());
        Assert.True(Decisions(saved.RootElement) > Decisions(result));
    }

    [Fact]
    public void TheInputSchema_TakesTheFolderAndTheCheck_AndTheOutputSchemaNamesWhatEachChangesetCarries()
    {
        using var input = JsonDocument.Parse(DraftChangesetTool.InputSchemaJson);
        using var output = JsonDocument.Parse(DraftChangesetTool.OutputSchemaJson);

        string[] properties = [.. input.RootElement.GetProperty("properties").EnumerateObject().Select(p => p.Name)];
        Assert.Superset(new HashSet<string> { "outFolder", "outPrefix", "check", "cards", "cardsPath", "studySurnames" }, properties.ToHashSet());
        var changeset = output.RootElement.GetProperty("properties").GetProperty("changesets").GetProperty("items");
        Assert.Equal(
            ["number", "path", "sha256", "success", "errors", "items", "difficulty", "cards", "findings", "decisions", "decisionsSummary"],
            changeset.GetProperty("required").EnumerateArray().Select(r => r.GetString()));
    }
}
