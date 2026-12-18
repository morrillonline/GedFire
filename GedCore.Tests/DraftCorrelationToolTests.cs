using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Matching;
using GedFire.Mcp;
using GedFire.Schemas;
using Json.Schema;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

public class DraftCorrelationToolTests : IDisposable
{
    readonly TempDocumentSessions _sessions = new();
    readonly CorrelationFixtures _files;

    public DraftCorrelationToolTests() => _files = new(_sessions.NewFolder());

    public void Dispose()
    {
        _sessions.Dispose();
        _files.Dispose();
    }

    string OutPath => Path.Combine(_files.Folder, "draft.json");

    async Task<(JsonElement Result, JsonObject? Edit)> Draft(
        string ged, string[] findings, string[]? context = null, int? surveyYears = null, string[]? surnames = null)
    {
        var tool = new DraftCorrelationTool(_sessions.Open(ged), new ToolGate(), NicknameDirectory.LoadEmbedded());
        var result = await tool.HandleAsync(new DraftCorrelationArguments(CorrelationFixtures.Paths(findings), CorrelationFixtures.Arg(JsonSerializer.Serialize(OutPath)))
        {
            ContextFindingPaths = context is null ? default : CorrelationFixtures.Paths(context),
            SurveyYears = surveyYears is int years ? CorrelationFixtures.Arg(years.ToString()) : default,
            StudySurnames = surnames is null ? default : CorrelationFixtures.Paths(surnames),
        }, CancellationToken.None);
        Assert.NotEqual(true, result.IsError);
        return (result.StructuredContent!.Value, File.Exists(OutPath) ? CorrelationFixtures.Read(OutPath) : null);
    }

    static JsonObject Entry(JsonObject edit, int index = 0) => edit["entries"]![index]!.AsObject();

    static IEnumerable<string> Codes(JsonObject entry) => entry["todos"]!.AsArray().Select(t => t!["code"]!.GetValue<string>());

    [Fact]
    public async Task PlaceholdersLinkedToTheirRecordPersons_AreBoundToTheTreePeople_EachWithAConfirmTodo_AndTheAnchorsAreMatchRecords()
    {
        string path = _files.Write(CorrelationFixtures.Household());

        var (_, edit) = await Draft(CorrelationFixtures.Ged, [path]);

        var entry = Entry(edit!);
        Assert.Equal("@I2@", entry["bind"]!["@NewI_wife@"]!.GetValue<string>());
        Assert.Equal("@I3@", entry["bind"]!["@NewI_son@"]!.GetValue<string>());
        Assert.Equal(2, Codes(entry).Count(c => c == "confirm-binding"));
        var anchors = await MatchRecordAnchors(path, "@I1@");
        Assert.True(JsonNode.DeepEquals(anchors, entry["argument"]!["anchors"]));
        Assert.Equal("match", entry["verdict"]!.GetValue<string>());
        Assert.True(entry["draft"]!.GetValue<bool>());
    }

    async Task<JsonNode> MatchRecordAnchors(string path, string xref)
    {
        var tool = new MatchRecordTool(_sessions.Open(CorrelationFixtures.Ged), new ToolGate(), NicknameDirectory.LoadEmbedded());
        var result = await tool.HandleAsync(new MatchRecordArguments(default, default, default, default)
        {
            FindingPath = CorrelationFixtures.Arg(JsonSerializer.Serialize(path)), Compact = CorrelationFixtures.Arg("true"),
        }, CancellationToken.None);
        var candidate = result.StructuredContent!.Value.GetProperty("persons")[0].GetProperty("candidates").EnumerateArray()
            .Single(c => c.GetProperty("xref").GetString() == xref);
        return JsonNode.Parse(candidate.GetProperty("anchors").GetRawText())!;
    }

    [Fact]
    public async Task ANamesakeWhoDiedBeforeTheEvent_IsExcludedByThatContradiction_AndAnUncontradictedRunnerUpIsATodo()
    {
        string path = _files.Write(CorrelationFixtures.Household());

        var (_, edit) = await Draft(CorrelationFixtures.Ged, [path], surveyYears: 25);

        var entry = Entry(edit!);
        var exclusion = Assert.Single(entry["argument"]!["exclusions"]!.AsArray());
        Assert.Equal("@I10@", exclusion!["xref"]!.GetValue<string>());
        Assert.Equal("deathYear", exclusion["contradiction"]!["field"]!.GetValue<string>());
        Assert.Equal("1840", exclusion["contradiction"]!["tree"]!.GetValue<string>());
        var rival = entry["todos"]!.AsArray().Single(t => t!["code"]!.GetValue<string>() == "unexcluded-rival");
        Assert.Contains("@I11@", rival!["message"]!.GetValue<string>());
    }

    [Fact]
    public async Task WithoutSurveyYears_NoSurveyRowIsExcluded()
    {
        var (_, edit) = await Draft(CorrelationFixtures.Ged, [_files.Write(CorrelationFixtures.Household())]);

        Assert.Null(Entry(edit!)["argument"]!["exclusions"]);
    }

    [Fact]
    public async Task ABirthTheTreeHoldsInAnotherYear_IsAConflictTodo()
    {
        var finding = CorrelationFixtures.Household();
        finding["draft"]!["facts"]!.AsArray().Add(JsonNode.Parse("""{ "record": "@I1@", "fact": "BIRT", "date": "1801", "quay": 1 }"""));

        var (_, edit) = await Draft(CorrelationFixtures.Ged, [_files.Write(finding)]);

        var conflict = Entry(edit!)["todos"]!.AsArray().Single(t => t!["code"]!.GetValue<string>() == "tree-conflict");
        Assert.Contains("\"1801\" differs from the tree's \"12 MAR 1799\"", conflict!["message"]!.GetValue<string>());
    }

    [Fact]
    public async Task OneNewPersonUnderTwoPlaceholdersAndSpellings_IsProposedOntoTheFullestName_WithATodoInEachEntry()
    {
        string first = _files.Write(Sister("F-201", "@NewI_abi@", "Abigail /Quillfeather/"));
        string second = _files.Write(Sister("F-202", "@NewI_a@", "A /Quilfeather/"));

        var (result, edit) = await Draft(CorrelationFixtures.Ged, [first, second]);

        var renamed = Entry(edit!, 1);
        Assert.Equal("@NewI_abi@", renamed["rename"]!["@NewI_a@"]!.GetValue<string>());
        Assert.Equal("Abigail /Quillfeather/", renamed["people"]!["@NewI_abi@"]!["name"]!.GetValue<string>());
        Assert.Null(Entry(edit!, 0)["rename"]);
        Assert.Contains("same-person", Codes(Entry(edit!, 0)));
        Assert.Contains("same-person", Codes(renamed));
        var group = Assert.Single(result.GetProperty("groups").EnumerateArray());
        Assert.Equal("@NewI_abi@", group.GetProperty("placeholder").GetString());
    }

    static JsonObject Sister(string id, string placeholder, string name)
    {
        var finding = CorrelationFixtures.Household(id);
        finding["draft"]!["people"] = JsonNode.Parse($$"""[ { "xref": "{{placeholder}}", "name": "{{name}}", "sex": "F" } ]""");
        finding.Remove("draftGaps");
        return finding;
    }

    [Fact]
    public async Task AMemberDeclaredByAContextFinding_IsListedForTheCaller_AndGetsNoEntry()
    {
        string drafted = _files.Write(Sister("F-201", "@NewI_abi@", "Abigail /Quillfeather/"));
        string context = _files.Write(Sister("F-202", "@NewI_a@", "A /Quilfeather/"));

        var (result, edit) = await Draft(CorrelationFixtures.Ged, [drafted], [context]);

        Assert.Single(edit!["entries"]!.AsArray());
        var members = Assert.Single(result.GetProperty("groups").EnumerateArray()).GetProperty("members");
        Assert.True(members.EnumerateArray().Single(m => m.GetProperty("finding").GetString() == "F-202").GetProperty("context").GetBoolean());
    }

    [Fact]
    public async Task TwoFindingsGivingOneRecordDifferentBirthYears_AreEachToldOfTheOther()
    {
        var early = CorrelationFixtures.Household("F-203");
        early["draft"]!["facts"]!.AsArray().Add(JsonNode.Parse("""{ "record": "@I1@", "fact": "BIRT", "date": "12 MAR 1799", "quay": 1 }"""));
        var late = CorrelationFixtures.Household("F-204");
        late["draft"]!["facts"]!.AsArray().Add(JsonNode.Parse("""{ "record": "@I1@", "fact": "BIRT", "date": "ABT 1805", "quay": 1 }"""));

        var (_, edit) = await Draft(CorrelationFixtures.Ged, [_files.Write(early), _files.Write(late)]);

        Assert.Contains("finding-conflict", Codes(Entry(edit!, 0)));
        Assert.Contains("finding-conflict", Codes(Entry(edit!, 1)));
    }

    [Fact]
    public async Task AWifeNamedByHerHusbandsSurnameOnACensus_IsAMarriedNameTodo()
    {
        var (_, edit) = await Draft(CorrelationFixtures.Ged, [_files.Write(CorrelationFixtures.Household())]);

        var todo = Entry(edit!)["todos"]!.AsArray().Single(t => t!["code"]!.GetValue<string>() == "married-name");
        Assert.StartsWith("Hannah Quillfeather carries her husband's surname", todo!["message"]!.GetValue<string>());
    }

    [Fact]
    public async Task AParentOutsideTheStudysSurnames_IsProposedForDrop()
    {
        var finding = CorrelationFixtures.Household();
        finding["record"]!["persons"]![1]!["role"] = "mother";
        finding["record"]!["persons"]![0]!["role"] = "subject";

        var (_, edit) = await Draft(CorrelationFixtures.Ged, [_files.Write(finding)], surnames: ["Thistlewood"]);

        var entry = Entry(edit!);
        Assert.Equal("@NewI_wife@", Assert.Single(entry["drop"]!.AsArray())!.GetValue<string>());
        Assert.Contains("out-of-scope-parent", Codes(entry));
    }

    [Fact]
    public async Task AFindingAlreadyCorrelated_IsSkippedAndListed()
    {
        var finding = CorrelationFixtures.Household();
        finding.Insert(1, "verdict", "unmatched");

        var (result, edit) = await Draft(CorrelationFixtures.Ged, [_files.Write(finding)]);

        Assert.Null(edit);
        Assert.Equal("already correlated (verdict unmatched)", Assert.Single(result.GetProperty("skipped").EnumerateArray()).GetProperty("reason").GetString());
    }

    [Fact]
    public async Task AConsumedFinding_IsSkippedAndListedAsConsumed()
    {
        var finding = CorrelationFixtures.Household();
        finding["consumed"] = JsonNode.Parse("""[ { "on": "2026-12-17", "changeset": "a.changes.json", "report": null } ]""");

        var (result, edit) = await Draft(CorrelationFixtures.Ged, [_files.Write(finding)]);

        Assert.Null(edit);
        var skipped = Assert.Single(result.GetProperty("skipped").EnumerateArray());
        Assert.Equal(("F-200", "consumed: changeset a.changes.json wrote its claims to the tree on 2026-12-17"),
            (skipped.GetProperty("finding").GetString(), skipped.GetProperty("reason").GetString()));
    }

    [Fact]
    public async Task ADeadEnd_IsSkippedAndListed()
    {
        var (result, edit) = await Draft(CorrelationFixtures.Ged, [_files.Write(JsonNode.Parse(DeadEndFixture.File())!.AsObject())]);

        Assert.Null(edit);
        var skipped = Assert.Single(result.GetProperty("skipped").EnumerateArray());
        Assert.Equal(("F-dead", "is a dead end, a search that found nothing, which is never correlated"),
            (skipped.GetProperty("finding").GetString(), skipped.GetProperty("reason").GetString()));
    }

    [Fact]
    public async Task TheEditWritten_ConformsToTheCorrelationSchema()
    {
        var (_, edit) = await Draft(CorrelationFixtures.Ged, [_files.Write(CorrelationFixtures.Household())], surveyYears: 25);

        var schema = JsonSchema.FromText(SchemaCatalog.Correlation.Document().ToJsonString());
        var evaluation = schema.Evaluate(JsonDocument.Parse(edit!.ToJsonString()).RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
        Assert.True(evaluation.IsValid, JsonSerializer.Serialize(evaluation));
    }

    [Fact]
    public async Task TheEditPassedToCorrelateFindingUnedited_IsRefused_NamingEachDraftEntry()
    {
        string path = _files.Write(CorrelationFixtures.Household());
        await Draft(CorrelationFixtures.Ged, [path]);

        var result = await new CorrelateFindingTool(_sessions.Open(CorrelationFixtures.Ged), new ToolGate()).HandleAsync(
            new CorrelateFindingArguments(CorrelationFixtures.Paths(path)) { EditsPath = CorrelationFixtures.Arg(JsonSerializer.Serialize(OutPath)) },
            CancellationToken.None);

        var structured = result.StructuredContent!.Value;
        Assert.False(structured.GetProperty("success").GetBoolean());
        Assert.Contains("entries[0] is still marked draft: true", structured.GetProperty("errors")[0].GetString());
    }

    [Fact]
    public async Task NoFindingAndNoGedcomByteChanges()
    {
        var session = _sessions.Open(CorrelationFixtures.Ged, out string gedPath);
        string path = _files.Write(CorrelationFixtures.Household());
        string finding = CorrelationFixtures.Sha256(path), ged = CorrelationFixtures.Sha256(gedPath);

        await new DraftCorrelationTool(session, new ToolGate(), NicknameDirectory.LoadEmbedded()).HandleAsync(
            new DraftCorrelationArguments(CorrelationFixtures.Paths(path), CorrelationFixtures.Arg(JsonSerializer.Serialize(OutPath))), CancellationToken.None);

        Assert.True(File.Exists(OutPath));
        Assert.Equal(finding, CorrelationFixtures.Sha256(path));
        Assert.Equal(ged, CorrelationFixtures.Sha256(gedPath));
    }

    [Fact]
    public async Task AnExistingOutPath_IsRefusedWithoutOverwrite()
    {
        File.WriteAllText(OutPath, "{}");
        var tool = new DraftCorrelationTool(_sessions.Open(CorrelationFixtures.Ged), new ToolGate(), NicknameDirectory.LoadEmbedded());

        var result = await tool.HandleAsync(new DraftCorrelationArguments(
            CorrelationFixtures.Paths(_files.Write(CorrelationFixtures.Household())), CorrelationFixtures.Arg(JsonSerializer.Serialize(OutPath))), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains("already exists; pass overwrite: true", ((TextContentBlock)result.Content[0]).Text);
    }
}
