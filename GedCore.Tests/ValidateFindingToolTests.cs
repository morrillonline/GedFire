using System.Text.Json;
using GedFire;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

public class ValidateFindingToolTests : IDisposable
{
    readonly TempDocumentSessions _sessions = new();
    readonly string _dir;

    public ValidateFindingToolTests() => _dir = _sessions.NewFolder();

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
        1 NAME Ezra /Quillfeather/
        1 SEX M
        0 @S1@ SOUR
        1 TITL Fictional County Register
        0 TRLR
        """;

    static JsonElement Arg(string json) => JsonDocument.Parse(json).RootElement.Clone();

    static JsonElement Structured(CallToolResult result) => result.StructuredContent!.Value;

    string WriteFixture(string name)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, FindingFixtures.Read(name));
        return path;
    }

    static ValidateFindingArguments Paths(bool requireDraft, params string[] paths) =>
        new(Arg(JsonSerializer.Serialize(paths)), default, default, Arg(requireDraft ? "true" : "false"));

    public static IEnumerable<object[]> Fixtures() => FindingFixtures.Names.Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(Fixtures))]
    public async Task ReadyToDraft_IsExactlyWhenDraftChangesetCompilesTheFile_WithTheSameErrors(string name)
    {
        var session = _sessions.Open(Ged);
        string path = WriteFixture(name);

        var validated = Structured(await new ValidateFindingTool(session, new ToolGate()).HandleAsync(Paths(true, path), CancellationToken.None));
        var drafted = Structured(await new DraftChangesetTool(session, new ToolGate()).HandleAsync(
            new DraftChangesetArguments(default, default, Arg(JsonSerializer.Serialize(new[] { path })), default, default), CancellationToken.None));

        var finding = validated.GetProperty("findings")[0];
        Assert.Equal(drafted.GetProperty("success").GetBoolean(), finding.GetProperty("readyToDraft").GetBoolean());
        Assert.Equal(
            drafted.GetProperty("errors").EnumerateArray().Select(e => e.GetString()),
            finding.GetProperty("errors").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task EachFileIsReported_AndSuccessNeedsEveryOneValid()
    {
        var tool = new ValidateFindingTool(_sessions.Open(Ged), new ToolGate());

        var result = Structured(await tool.HandleAsync(Paths(false, WriteFixture("F-100.json"), WriteFixture("F-103.json")), CancellationToken.None));

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.True(result.GetProperty("documentChecked").GetBoolean());
        var findings = result.GetProperty("findings");
        Assert.Equal(2, findings.GetArrayLength());
        Assert.EndsWith("F-100.json", findings[0].GetProperty("file").GetString());
        Assert.True(findings[0].GetProperty("valid").GetBoolean());
        Assert.False(findings[1].GetProperty("valid").GetBoolean());
    }

    [Fact]
    public async Task WithoutADocument_TheShapeAloneIsChecked()
    {
        var result = Structured(await new ValidateFindingTool(null, new ToolGate(), paths: ToolPaths.Within(_dir)).HandleAsync(Paths(false, WriteFixture("F-104.json")), CancellationToken.None));

        Assert.True(result.GetProperty("success").GetBoolean());
        Assert.False(result.GetProperty("documentChecked").GetBoolean());
        Assert.False(result.GetProperty("findings")[0].GetProperty("bindings")[0].TryGetProperty("exists", out _));
    }

    [Fact]
    public async Task FindingsEntries_AreCheckedLikeDraftChangesetsFindings()
    {
        using var file = JsonDocument.Parse(FindingFixtures.Read("F-104.json"));
        string entries = "[" + file.RootElement.GetProperty("draft").GetRawText() + "]";

        var result = Structured(await new ValidateFindingTool(_sessions.Open(Ged), new ToolGate()).HandleAsync(
            new ValidateFindingArguments(default, Arg(entries), default, default), CancellationToken.None));

        var finding = result.GetProperty("findings")[0];
        Assert.Equal(JsonValueKind.Null, finding.GetProperty("file").ValueKind);
        Assert.Equal("findings[0].target.xref @I99@ is not a record in the document.", finding.GetProperty("errors")[0].GetString());
    }

    [Fact]
    public async Task ABatchWhoseFactCitesAnotherFileOfIt_IsValid_AsDraftChangesetCompilesIt()
    {
        var session = _sessions.Open(Ged);
        string[] paths = [WriteFixture("F-105.json"), WriteFixture("F-106.json")];

        var validated = Structured(await new ValidateFindingTool(session, new ToolGate()).HandleAsync(Paths(true, paths), CancellationToken.None));
        var drafted = Structured(await new DraftChangesetTool(session, new ToolGate()).HandleAsync(
            new DraftChangesetArguments(default, default, Arg(JsonSerializer.Serialize(paths)), default, default), CancellationToken.None));

        Assert.True(drafted.GetProperty("success").GetBoolean());
        Assert.True(validated.GetProperty("success").GetBoolean(), validated.ToString());
        Assert.All(validated.GetProperty("findings").EnumerateArray(), f => Assert.True(f.GetProperty("readyToDraft").GetBoolean()));
    }

    [Fact]
    public async Task ASingleFileWhoseFactCitesTheFileBesideIt_IsValid()
    {
        WriteFixture("F-105.json");

        var result = Structured(await new ValidateFindingTool(null, new ToolGate(), paths: ToolPaths.Within(_dir)).HandleAsync(Paths(true, WriteFixture("F-106.json")), CancellationToken.None));

        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
    }

    [Fact]
    public async Task AFactCitingAFindingAboutAnotherPersonStagedBesideIt_IsValid_AndDraftsAsACitationOnly()
    {
        File.WriteAllText(Path.Combine(_dir, "F-105.json"), FindingFixtures.Read("F-105.json")
            .Replace("\"target\": { \"xref\": \"@I1@\", \"card\": \"enrich-life\" }", "\"target\": { \"xref\": \"@I2@\", \"card\": \"new-spouse\" }")
            .Replace("\"record\": \"@I1@\"", "\"record\": \"@I2@\""));
        var session = _sessions.Open(Ged);
        string[] paths = [WriteFixture("F-100.json"), WriteFixture("F-106.json")];

        var validated = Structured(await new ValidateFindingTool(session, new ToolGate()).HandleAsync(Paths(true, paths), CancellationToken.None));
        var drafted = Structured(await new DraftChangesetTool(session, new ToolGate()).HandleAsync(
            new DraftChangesetArguments(default, default, Arg(JsonSerializer.Serialize(paths)), default, default), CancellationToken.None));

        Assert.True(validated.GetProperty("success").GetBoolean(), validated.ToString());
        Assert.True(drafted.GetProperty("success").GetBoolean(), drafted.ToString());
        var changeset = drafted.GetProperty("changeset");
        var items = changeset.GetProperty("items").EnumerateArray().ToList();
        Assert.All(items, item => Assert.StartsWith("@I1@", item.GetProperty("target").GetString()));
        Assert.DoesNotContain(items.SelectMany(i => i.GetProperty("ops").EnumerateArray()), op => op.GetProperty("op").GetString() == "createOrUpdateVital" && op.GetProperty("fact").GetString() == "CENS");
        var cited = Assert.Single(changeset.GetProperty("findings").EnumerateArray(), f => f.GetProperty("id").GetString() == "F-105");
        Assert.False(cited.TryGetProperty("item", out _));
    }

    [Fact]
    public async Task ACiteOfAFindingNotStaged_IsRefusedByBothTools_InTheSameWords()
    {
        var session = _sessions.Open(Ged);
        string[] paths = [WriteFixture("F-106.json")];

        var validated = Structured(await new ValidateFindingTool(session, new ToolGate()).HandleAsync(Paths(true, paths), CancellationToken.None));
        var drafted = Structured(await new DraftChangesetTool(session, new ToolGate()).HandleAsync(
            new DraftChangesetArguments(default, default, Arg(JsonSerializer.Serialize(paths)), default, default), CancellationToken.None));

        const string error = "facts[0].cites[0].finding \"F-105\" is not a finding of this draft, nor a finding file in or beside its folder (F-105.json).";
        Assert.EndsWith(error, Assert.Single(validated.GetProperty("findings")[0].GetProperty("errors").EnumerateArray()).GetString());
        Assert.EndsWith(error, Assert.Single(drafted.GetProperty("errors").EnumerateArray()).GetString());
    }

    // A census taken thirty years after the birth it implies, graded as if it recorded the birth.
    const string LaterRecordBirth = """
        {
          "draft": {
            "id": "F-200",
            "extract": "Ezra Quillfeather, 30, farmer, born about 1850.",
            "source": { "name": "Fictional County Register", "locator": "Census 1880, p. 3", "class": "original", "information": "primary" },
            "target": { "xref": "@I1@", "card": "enrich-birth" },
            "facts": [ { "record": "@I1@", "fact": "BIRT", "date": "ABT 1850", "quay": 2 } ]
          },
          "record": {
            "persons": [ { "name": "Ezra Quillfeather", "xref": "@I1@", "age": 30 } ],
            "event": { "date": "1880", "type": "census" }
          }
        }
        """;

    [Fact]
    public async Task AFindingReadyToDraft_CarriesTheEvidenceWarningsCheckPlausibilityGivesItsChangeset()
    {
        var session = _sessions.Open(Ged, out string gedPath);
        string path = Path.Combine(_dir, "F-200.json");
        File.WriteAllText(path, LaterRecordBirth);

        var validated = Structured(await new ValidateFindingTool(session, new ToolGate()).HandleAsync(Paths(false, path), CancellationToken.None));
        var finding = validated.GetProperty("findings")[0];
        Assert.True(finding.GetProperty("valid").GetBoolean(), finding.ToString());
        var warning = Assert.Single(finding.GetProperty("warnings").EnumerateArray(), w => w.GetProperty("code").GetString() == "GEN511");
        Assert.Equal("Warning", warning.GetProperty("severity").GetString());

        string changeset = Path.Combine(_dir, "changeset.json");
        var drafted = Structured(await new DraftChangesetTool(session, new ToolGate()).HandleAsync(
            new DraftChangesetArguments(default, default, Arg(JsonSerializer.Serialize(new[] { path })), Arg(JsonSerializer.Serialize(changeset)), default),
            CancellationToken.None));
        Assert.True(drafted.GetProperty("success").GetBoolean(), drafted.ToString());
        var checkedChangeset = Structured(await new CheckPlausibilityTool(gedPath, new ToolGate()).HandleAsync(
            changeset, "all", default, Arg(JsonSerializer.Serialize(new[] { path })), CancellationToken.None));
        var plausibility = Assert.Single(checkedChangeset.GetProperty("diagnostics").EnumerateArray(), d => d.GetProperty("code").GetString() == "GEN511");
        Assert.Equal(plausibility.GetProperty("message").GetString(), warning.GetProperty("message").GetString());
    }

    [Fact]
    public async Task AFindingNotReady_OrWithoutADocument_CarriesNoWarnings()
    {
        string path = Path.Combine(_dir, "F-200.json");
        File.WriteAllText(path, LaterRecordBirth.Replace("\"draft\": {", "\"draftGaps\": [\"the birth place\"],\n  \"draft\": {"));

        var notReady = Structured(await new ValidateFindingTool(_sessions.Open(Ged), new ToolGate()).HandleAsync(Paths(false, path), CancellationToken.None));
        File.WriteAllText(path, LaterRecordBirth);
        var noDocument = Structured(await new ValidateFindingTool(null, new ToolGate(), paths: ToolPaths.Within(_dir)).HandleAsync(Paths(false, path), CancellationToken.None));

        Assert.False(notReady.GetProperty("findings")[0].GetProperty("readyToDraft").GetBoolean());
        Assert.Empty(notReady.GetProperty("findings")[0].GetProperty("warnings").EnumerateArray());
        Assert.Empty(noDocument.GetProperty("findings")[0].GetProperty("warnings").EnumerateArray());
    }

    // An Ezra who married Mary, and a younger Ezra, unmarried, whom an 1880 household with a wife rules out by age.
    const string RivalGed = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Ezra /Quillfeather/
        1 SEX M
        1 BIRT
        2 DATE 1850
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Mary /Quillfeather/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Ezra /Quillfeather/
        1 SEX M
        1 BIRT
        2 DATE 1867
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        0 @S1@ SOUR
        1 TITL Fictional County Register
        0 TRLR
        """;

    static string HouseholdFinding(string argument) => $$"""
        {
          "draft": {
            "id": "F-300",
            "extract": "Ezra Quillfeather, 30, farmer; Mary, wife.",
            "source": { "name": "Fictional County Register", "locator": "Census 1880, p. 4", "class": "original", "information": "primary" },
            "target": { "xref": "@I1@", "card": "biography" },
            "facts": [ { "record": "@I1@", "fact": "OCCU", "value": "farmer", "quay": 2 } ]
          },
          {{argument}}
          "record": {
            "persons": [ { "name": "Ezra Quillfeather", "sex": "M", "age": 30 }, { "name": "Mary Quillfeather", "sex": "F" } ],
            "relationships": [ { "type": "spouse-of", "from": 1, "to": 0 } ],
            "event": { "date": "1880", "type": "census" }
          }
        }
        """;

    [Fact]
    public async Task AnArgumentCopiedUnchangedFromMatchRecord_IsValid_AndAStaleContradictionIsNot()
    {
        var session = _sessions.Open(RivalGed);
        string path = Path.Combine(_dir, "F-300.json");
        File.WriteAllText(path, HouseholdFinding(""));
        var matched = Structured(await new MatchRecordTool(session, new ToolGate(), GedCore.Matching.NicknameDirectory.LoadEmbedded()).HandleAsync(
            new MatchRecordArguments(default, default, default, Arg("0")) { FindingPath = Arg(JsonSerializer.Serialize(path)) }, CancellationToken.None));
        var ezra = matched.GetProperty("persons")[0];
        var anchors = ezra.GetProperty("candidates")[0].GetProperty("anchors");
        var rival = ezra.GetProperty("sameNameSurvey").EnumerateArray().Single(s => s.GetProperty("xref").GetString() == "@I3@");
        var contradiction = rival.GetProperty("contradictions")[0];
        Assert.Equal("A1", anchors[0].GetProperty("class").GetString());
        Assert.Equal("birthYear", contradiction.GetProperty("field").GetString());

        string Argument(string tree) => $$"""
            "argument": {
              "anchors": {{anchors.GetRawText()}},
              "identity": "match_record: one Ezra married to Mary.",
              "exclusions": [ { "xref": "@I3@", "contradiction": {{contradiction.GetRawText().Replace("\"1867\"", tree)}} } ]
            },
            """;
        File.WriteAllText(path, HouseholdFinding(Argument("\"1867\"")));
        var copied = Structured(await new ValidateFindingTool(session, new ToolGate()).HandleAsync(Paths(true, path), CancellationToken.None));
        File.WriteAllText(path, HouseholdFinding(Argument("\"1866\"")));
        var stale = Structured(await new ValidateFindingTool(session, new ToolGate()).HandleAsync(Paths(true, path), CancellationToken.None));

        Assert.True(copied.GetProperty("success").GetBoolean(), copied.ToString());
        Assert.EndsWith(
            "argument.exclusions[0].contradiction.tree \"1866\" does not match the tree, which holds \"1867\" for @I3@ birthYear; copy the contradiction from match_record again.",
            Assert.Single(stale.GetProperty("findings")[0].GetProperty("errors").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task FindingsEntriesMayCiteEachOther()
    {
        string entries = "[" + string.Join(",", new[] { "F-105.json", "F-106.json" }.Select(name =>
            JsonDocument.Parse(FindingFixtures.Read(name)).RootElement.GetProperty("draft").GetRawText())) + "]";

        var result = Structured(await new ValidateFindingTool(_sessions.Open(Ged), new ToolGate()).HandleAsync(
            new ValidateFindingArguments(default, Arg(entries), default, default), CancellationToken.None));

        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
    }

    [Fact]
    public async Task GarbledTextInAFinding_IsRefusedAtItsPath_WhileForeignTextPasses()
    {
        const string entries = """
            [ { "id": "F-1", "extract": "Ezra Quillfeather, born in Łódź; Événement à Århus Ã¢â‚¬Â¦ José Núñez …",
                "source": { "name": "Fictional County Register", "locator": "p. 9", "class": "original", "information": "primary" },
                "target": { "xref": "@I1@" },
                "facts": [ { "record": "@I1@", "fact": "BIRT", "date": "4 May 1801", "place": "Łódź, Polska", "quay": 3 } ] } ]
            """;

        var result = Structured(await new ValidateFindingTool(_sessions.Open(Ged), new ToolGate()).HandleAsync(
            new ValidateFindingArguments(default, Arg(entries), default, default), CancellationToken.None));

        Assert.Equal(
            "findings[0].extract has garbled characters \"Ã¢â‚¬Â¦\" (UTF-8 text misread as Windows-1252); it should read \"…\".",
            Assert.Single(result.GetProperty("findings")[0].GetProperty("errors").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task AFamilyEventOnAPerson_IsRefused_NamingThePath()
    {
        const string entries = """
            [ { "id": "F-1", "extract": "Married 4 May 1901 at Elmford",
                "source": { "name": "Fictional County Register", "locator": "p. 9", "class": "original", "information": "primary" },
                "target": { "xref": "@I1@" },
                "facts": [ { "record": "@I1@", "fact": "MARR", "date": "4 May 1901", "quay": 3 } ] } ]
            """;

        var result = Structured(await new ValidateFindingTool(_sessions.Open(Ged), new ToolGate()).HandleAsync(
            new ValidateFindingArguments(default, Arg(entries), default, default), CancellationToken.None));

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Contains(result.GetProperty("findings")[0].GetProperty("errors").EnumerateArray(), e =>
            e.GetString()!.StartsWith("findings[0].facts[0].record @I1@ is a person, but MARR is a family event"));
    }

    [Fact]
    public async Task FindingPathsWithFindings_IsRefused()
    {
        var result = await new ValidateFindingTool(null, new ToolGate(), paths: ToolPaths.Within(_dir)).HandleAsync(
            new ValidateFindingArguments(Arg("[\"a.json\"]"), Arg("[{}]"), default, default), CancellationToken.None);

        Assert.True(result.IsError);
    }

    [Fact]
    public async Task NoFindings_IsRefused()
    {
        var result = await new ValidateFindingTool(null, new ToolGate(), paths: ToolPaths.Within(_dir)).HandleAsync(
            new ValidateFindingArguments(default, default, default, default), CancellationToken.None);

        Assert.True(result.IsError);
    }

    [Fact]
    public async Task ValidatingNeverWritesTheDocument()
    {
        var session = _sessions.Open(Ged, out string gedPath);
        byte[] before = File.ReadAllBytes(gedPath);

        await new ValidateFindingTool(session, new ToolGate()).HandleAsync(Paths(false, WriteFixture("F-100.json")), CancellationToken.None);

        Assert.Equal(before, File.ReadAllBytes(gedPath));
    }

    // F-100 without its draft.id, so write may give it one.
    static string NewFinding(Func<string, string>? change = null) =>
        (change ?? (s => s))(FindingFixtures.Read("F-100.json").Replace("\"id\": \"F-100\",", ""));

    ValidateFindingArguments Write(string finding) =>
        new(default, default, default, default, Arg($$"""
            { "folder": {{JsonSerializer.Serialize(_dir)}}, "site": "fictional-archive", "recordKey": "burials/12", "finding": {{finding}} }
            """));

    string Written => Path.Combine(_dir, "F-9eacde35d736.json");

    [Fact]
    public async Task Write_CreatesTheFindingUnderItsRecordsId_WithMetaAsGiven()
    {
        var result = Structured(await new ValidateFindingTool(_sessions.Open(Ged), new ToolGate()).HandleAsync(Write(NewFinding()), CancellationToken.None));

        var finding = result.GetProperty("findings")[0];
        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        Assert.Equal("F-9eacde35d736", finding.GetProperty("id").GetString());
        Assert.Equal(Written, finding.GetProperty("path").GetString());
        using var file = JsonDocument.Parse(File.ReadAllText(Written));
        Assert.Equal("F-9eacde35d736", file.RootElement.GetProperty("draft").GetProperty("id").GetString());
        Assert.Equal("""{ "status": "new", "anything": [1, 2] }""", file.RootElement.GetProperty("meta").GetRawText());
    }

    [Fact]
    public async Task Write_OfARecordAlreadyWritten_IsRefused_AndChangesNothing()
    {
        var tool = new ValidateFindingTool(_sessions.Open(Ged), new ToolGate());
        await tool.HandleAsync(Write(NewFinding()), CancellationToken.None);
        byte[] before = File.ReadAllBytes(Written);

        var again = await tool.HandleAsync(Write(NewFinding(s => s.Replace("\"new\"", "\"changed\""))), CancellationToken.None);

        Assert.True(again.IsError);
        Assert.Equal(before, File.ReadAllBytes(Written));
    }

    [Fact]
    public async Task Write_OfAnInvalidFinding_WritesNothing()
    {
        var result = Structured(await new ValidateFindingTool(_sessions.Open(Ged), new ToolGate()).HandleAsync(
            Write(NewFinding(s => s.Replace("\"quay\": 3", "\"quay\": 3, \"class\": \"derivative\""))), CancellationToken.None));

        var finding = result.GetProperty("findings")[0];
        Assert.False(finding.GetProperty("valid").GetBoolean());
        Assert.Contains(finding.GetProperty("errors").EnumerateArray(), e => e.GetString()!.Contains("supports at most 2"));
        Assert.False(finding.TryGetProperty("path", out _));
        Assert.False(File.Exists(Written));
    }

    [Fact]
    public async Task Write_OfAFindingWithAnOpenGap_WritesIt()
    {
        var result = Structured(await new ValidateFindingTool(_sessions.Open(Ged), new ToolGate()).HandleAsync(
            Write(NewFinding(s => s.Replace("\"draft\": {", "\"draftGaps\": [\"unbound: @NewI_wife@ Hannah Quillfeather (wife)\"],\n  \"draft\": {"))),
            CancellationToken.None));

        var finding = result.GetProperty("findings")[0];
        Assert.False(finding.GetProperty("readyToDraft").GetBoolean());
        Assert.Equal(Written, finding.GetProperty("path").GetString());
        Assert.True(File.Exists(Written));
    }

    const string Consumed = "\"consumed\": [ { \"on\": \"2026-12-17\", \"changeset\": \"a.changes.json\", \"report\": null } ],";

    [Fact]
    public async Task Write_OfAFindingThatCarriesConsumed_IsRefused()
    {
        var result = await new ValidateFindingTool(null, new ToolGate(), paths: ToolPaths.Within(_dir)).HandleAsync(
            Write(NewFinding(s => s.Replace("\"draft\": {", Consumed + "\n  \"draft\": {"))), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains("write.finding.consumed is apply_changeset's", ((TextContentBlock)result.Content[0]).Text);
        Assert.False(File.Exists(Written));
    }

    [Fact]
    public async Task Write_OverAConsumedFinding_IsRefusedNamingItsChangeset()
    {
        var tool = new ValidateFindingTool(_sessions.Open(Ged), new ToolGate());
        await tool.HandleAsync(Write(NewFinding()), CancellationToken.None);
        File.WriteAllText(Written, File.ReadAllText(Written).Replace("\"draft\": {", Consumed + "\n  \"draft\": {"));
        byte[] before = File.ReadAllBytes(Written);

        var again = await tool.HandleAsync(Write(NewFinding()), CancellationToken.None);

        Assert.True(again.IsError);
        Assert.Contains("is consumed: changeset a.changes.json", ((TextContentBlock)again.Content[0]).Text);
        Assert.Equal(before, File.ReadAllBytes(Written));
    }

    [Fact]
    public async Task Write_OfAFindingThatGivesItsOwnId_IsRefused()
    {
        var result = await new ValidateFindingTool(null, new ToolGate(), paths: ToolPaths.Within(_dir)).HandleAsync(
            Write(FindingFixtures.Read("F-100.json")), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.False(File.Exists(Written));
    }

    ValidateFindingArguments WriteDeadEnd(string finding, string? recordKey = null) =>
        new(default, default, default, default, Arg($$"""
            { "folder": {{JsonSerializer.Serialize(_dir)}}, "site": "fictional-archive",{{(recordKey is null ? "" : $" \"recordKey\": \"{recordKey}\",")}} "finding": {{finding}} }
            """));

    // The id R2 computes: the search, normalized, keyed under its site.
    static string DeadEndId => "F-" + Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(
        "fictional-archive|dead-end|fictional county register|ezra quillfeather|place:larkspur, fictional county;years:1840-1850")))[..12];

    [Fact]
    public async Task Write_OfADeadEndWithEmptyFacts_IsRefused_AndWithoutFacts_IsWrittenValidButNotReady()
    {
        var tool = new ValidateFindingTool(_sessions.Open(Ged), new ToolGate());

        var refused = Structured(await tool.HandleAsync(
            WriteDeadEnd(DeadEndFixture.File(id: null).Replace("\"purpose\"", "\"facts\": [], \"purpose\"")), CancellationToken.None));
        var written = Structured(await tool.HandleAsync(WriteDeadEnd(DeadEndFixture.File(id: null)), CancellationToken.None));

        Assert.False(refused.GetProperty("findings")[0].GetProperty("valid").GetBoolean());
        var finding = written.GetProperty("findings")[0];
        Assert.True(finding.GetProperty("valid").GetBoolean(), finding.ToString());
        Assert.False(finding.GetProperty("readyToDraft").GetBoolean());
        Assert.Equal(DeadEndId, finding.GetProperty("id").GetString());
        Assert.True(File.Exists(Path.Combine(_dir, DeadEndId + ".json")));
    }

    [Fact]
    public async Task Write_OfTheSameSearchAgain_SpacedAndOrderedOtherwise_IsRefusedAsADuplicate()
    {
        var tool = new ValidateFindingTool(_sessions.Open(Ged), new ToolGate());
        await tool.HandleAsync(WriteDeadEnd(DeadEndFixture.File(id: null)), CancellationToken.None);
        string again = DeadEndFixture.File(id: null)
            .Replace("\"Ezra Quillfeather\"", "\"  Ezra   QUILLFEATHER \"")
            .Replace("[\"place:Larkspur, Fictional County\", \"years:1840-1850\"]", "[\"years:1840-1850\", \"place:Larkspur,  Fictional County\"]");

        var result = await tool.HandleAsync(WriteDeadEnd(again), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains("already exists", ((TextContentBlock)result.Content[0]).Text);
    }

    [Fact]
    public async Task Write_OfADeadEndGivenARecordKey_IsRefused()
    {
        var result = await new ValidateFindingTool(null, new ToolGate(), paths: ToolPaths.Within(_dir)).HandleAsync(
            WriteDeadEnd(DeadEndFixture.File(id: null), recordKey: "burials/12"), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Empty(Directory.EnumerateFiles(_dir));
    }

    [Fact]
    public async Task Write_IntoAFolderOutsideTheGedcomsFolder_IsRefusedNamingTheField()
    {
        string outside = Path.GetTempPath();
        var arguments = new ValidateFindingArguments(default, default, default, default, Arg($$"""
            { "folder": {{JsonSerializer.Serialize(outside)}}, "site": "fictional-archive", "recordKey": "burials/12", "finding": {{NewFinding()}} }
            """));

        var result = await new ValidateFindingTool(_sessions.Open(Ged), new ToolGate()).HandleAsync(arguments, CancellationToken.None);

        Assert.True(result.IsError);
        Assert.StartsWith("write.folder", ((TextContentBlock)result.Content[0]).Text);
        Assert.Contains("is outside", ((TextContentBlock)result.Content[0]).Text);
    }
}
