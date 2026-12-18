using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Policy;
using GedFire.Mcp;

namespace GedCore.Tests;

public class CorrelateFindingToolTests : IDisposable
{
    readonly TempDocumentSessions _sessions = new();
    readonly CorrelationFixtures _files;

    public CorrelateFindingToolTests() => _files = new(_sessions.NewFolder());

    public void Dispose()
    {
        _sessions.Dispose();
        _files.Dispose();
    }

    const string Argument = """{ "anchors": [ { "class": "A2", "text": "The household maps onto Ezra's family." } ], "identity": "match_record surveyed the household." }""";

    async Task<JsonElement> Correlate(
        string edits, bool force = false, bool dryRun = false, string ged = CorrelationFixtures.Ged, string locked = "[]",
        ChangesetPolicy? policy = null, params string[] paths)
    {
        var tool = new CorrelateFindingTool(_sessions.Open(ged), new ToolGate(), policy);
        var result = await tool.HandleAsync(new CorrelateFindingArguments(CorrelationFixtures.Paths(paths))
        {
            Edits = CorrelationFixtures.Arg(edits),
            Force = CorrelationFixtures.Arg(force ? "true" : "false"),
            DryRun = CorrelationFixtures.Arg(dryRun ? "true" : "false"),
            Locked = CorrelationFixtures.Arg(locked),
        }, CancellationToken.None);
        Assert.NotEqual(true, result.IsError);
        return result.StructuredContent!.Value;
    }

    static string Edit(string id, string body) => $$"""{ "entries": [ { "id": "{{id}}", "verdict": "match", "argument": {{Argument}}{{body}} } ] }""";

    const string BindBoth = """, "bind": { "@NewI_wife@": "@I2@", "@NewI_son@": "@I3@" }""";

    [Fact]
    public async Task ABind_RewritesTheDraft_ClosesItsGap_BindsTheRecordPerson_AndLeavesMetaAlone()
    {
        string path = _files.Write(CorrelationFixtures.Household());
        string meta = CorrelationFixtures.Sha256(CorrelationFixtures.Read(path)["meta"]);
        string metaText = File.ReadAllText(path)[File.ReadAllText(path).IndexOf("\"meta\"")..];

        var result = await Correlate(Edit("F-200", BindBoth), paths: path);

        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        var file = CorrelationFixtures.Read(path);
        Assert.DoesNotContain("@NewI_wife@", file["draft"]!.ToJsonString());
        Assert.Equal(["@I2@", "@I3@"], file["draft"]!["existingPeople"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Null(file["draftGaps"]);
        Assert.Equal("@I2@", file["record"]!["persons"]![1]!["xref"]!.GetValue<string>());
        Assert.Null(file["record"]!["persons"]![1]!["placeholder"]);
        Assert.Equal("match", file["verdict"]!.GetValue<string>());
        Assert.Equal(meta, CorrelationFixtures.Sha256(file["meta"]));
        Assert.EndsWith(metaText, File.ReadAllText(path));
    }

    [Fact]
    public async Task AStrayKeyInOneEntry_RefusesTheBatch_NamingIt_AndWritesNeither()
    {
        string first = _files.Write(CorrelationFixtures.Household("F-200"));
        string second = _files.Write(CorrelationFixtures.Household("F-201"));
        string[] before = [CorrelationFixtures.Sha256(first), CorrelationFixtures.Sha256(second)];
        string edits = $$"""
            { "entries": [
              { "id": "F-200", "verdict": "match", "argument": {{Argument}}, "conflict": "BIRT 1799 or 1801" },
              { "id": "F-201", "verdict": "match", "argument": {{Argument}}{{BindBoth}} }
            ] }
            """;

        var result = await Correlate(edits, paths: [first, second]);

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.StartsWith("entries[0].conflict is not a recognized field", result.GetProperty("errors")[0].GetString());
        Assert.Equal<string>(before, [CorrelationFixtures.Sha256(first), CorrelationFixtures.Sha256(second)]);
    }

    [Fact]
    public async Task DroppingAMotherWhoseRelationAloneCreatedAFamily_RemovesHerTheRelationTheFamilyAndItsMarriage()
    {
        var finding = CorrelationFixtures.Household();
        var draft = finding["draft"]!.AsObject();
        draft["people"]!.AsArray().Add(JsonNode.Parse("""{ "xref": "@NewI_mother@", "name": "Orla /Brackenridge/", "sex": "F" }"""));
        draft["relations"] = JsonNode.Parse("""[ { "kind": "spouse", "person": "@I3@", "spouse": "@NewI_mother@", "family": "@NewF_1@", "quay": 2 } ]""");
        draft["facts"]!.AsArray().Add(JsonNode.Parse("""{ "record": "@NewF_1@", "fact": "MARR", "date": "1848", "quay": 1 }"""));
        string path = _files.Write(finding);

        var result = await Correlate(Edit("F-200", BindBoth + """, "drop": [ "@NewI_mother@" ]"""), paths: path);

        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        string written = CorrelationFixtures.Read(path)["draft"]!.ToJsonString();
        Assert.DoesNotContain("@NewI_mother@", written);
        Assert.DoesNotContain("@NewF_1@", written);
        Assert.DoesNotContain("MARR", written);
    }

    [Fact]
    public async Task ACiteOnlyBirthLessSpecificThanTheTrees_IsAGapNamingTheTreesDate()
    {
        var finding = CorrelationFixtures.Household();
        finding["draft"]!["facts"]!.AsArray().Add(JsonNode.Parse("""{ "record": "@I1@", "fact": "BIRT", "date": "1799", "citeOnly": true, "quay": 2 }"""));
        string path = _files.Write(finding);

        var result = await Correlate(Edit("F-200", BindBoth), paths: path);

        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        string gap = result.GetProperty("findings")[0].GetProperty("openGaps")[0].GetString()!;
        Assert.StartsWith("citeOnly: the tree holds 12 MAR 1799, Larkspur, Fictional County for BIRT on @I1@, more specific than this finding's 1799", gap);
    }

    [Fact]
    public async Task AnEditTheFindingCheckRefuses_WritesNothing_AndListsTheError()
    {
        string path = _files.Write(CorrelationFixtures.Household());
        string before = CorrelationFixtures.Sha256(path);
        const string Fact = """, "facts": [ { "record": "@I1@", "fact": "OCCU", "value": "blacksmith", "quay": 2, "excerpt": "blacksmith" } ]""";

        var result = await Correlate(Edit("F-200", BindBoth + Fact), paths: path);

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Contains(result.GetProperty("errors").EnumerateArray(), e => e.GetString()!.Contains("excerpt"));
        Assert.Equal(before, CorrelationFixtures.Sha256(path));
    }

    [Fact]
    public async Task TheSameBatchAppliedTwiceWithForce_WritesByteIdenticalFiles()
    {
        string path = _files.Write(CorrelationFixtures.Household());
        string edit = Edit("F-200", BindBoth + """, "openGaps": [ "the son's birth year is unconfirmed" ]""");

        await Correlate(edit, paths: path);
        string first = File.ReadAllText(path);
        var again = await Correlate(edit, force: true, paths: path);

        Assert.True(again.GetProperty("success").GetBoolean(), again.ToString());
        Assert.Equal(first, File.ReadAllText(path));
    }

    [Fact]
    public async Task AFindingAlreadyCorrelated_IsRefusedWithoutForce()
    {
        string path = _files.Write(CorrelationFixtures.Household());
        await Correlate(Edit("F-200", BindBoth), paths: path);

        var again = await Correlate(Edit("F-200", BindBoth), paths: path);

        Assert.Contains("already correlated (verdict match)", again.GetProperty("errors")[0].GetString());
    }

    [Fact]
    public async Task ASearchWithAReason_SetsTheFindingsSearch_AsGiven()
    {
        string path = _files.Write(CorrelationFixtures.Household());

        var result = await Correlate(Edit("F-200", BindBoth + $$""", "search": {{SearchFixture.Search}}, "reason": "From the research ledger." """), paths: path);

        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(SearchFixture.Search), CorrelationFixtures.Read(path)["draft"]!["search"]));
    }

    [Fact]
    public async Task ASearchWithoutAReason_IsRefused_AndChangesNothing()
    {
        string path = _files.Write(CorrelationFixtures.Household());
        string before = CorrelationFixtures.Sha256(path);

        var result = await Correlate(Edit("F-200", BindBoth + $$""", "search": {{SearchFixture.Search}}"""), paths: path);

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Equal("entries[0].search needs the entry's reason, saying why the finding's search is set.", result.GetProperty("errors")[0].GetString());
        Assert.Equal(before, CorrelationFixtures.Sha256(path));
    }

    [Fact]
    public async Task ASearchForADeadEnd_IsRefused_AndChangesNothing()
    {
        string path = _files.Write(JsonNode.Parse(DeadEndFixture.File())!.AsObject());
        string before = CorrelationFixtures.Sha256(path);

        var result = await Correlate(Edit("F-dead", $$""", "search": {{SearchFixture.Search}}, "reason": "From the research ledger." """), paths: path);

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Equal("F-dead: a dead end, a search that found nothing, is never correlated.", result.GetProperty("errors")[0].GetString());
        Assert.Equal(before, CorrelationFixtures.Sha256(path));
    }

    [Fact]
    public async Task AnEntryForADeadEnd_IsRefused_AndChangesNothing()
    {
        string path = _files.Write(JsonNode.Parse(DeadEndFixture.File())!.AsObject());
        string before = CorrelationFixtures.Sha256(path);

        var result = await Correlate("""{ "entries": [ { "id": "F-dead", "verdict": "unmatched" } ] }""", force: true, paths: path);

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Equal("F-dead: a dead end, a search that found nothing, is never correlated.", result.GetProperty("errors")[0].GetString());
        Assert.Equal(before, CorrelationFixtures.Sha256(path));
    }

    [Fact]
    public async Task ADryRun_ReportsTheFullResult_AndChangesNoFile()
    {
        string path = _files.Write(CorrelationFixtures.Household());
        string before = CorrelationFixtures.Sha256(path);

        var result = await Correlate(Edit("F-200", BindBoth), dryRun: true, paths: path);

        Assert.True(result.GetProperty("success").GetBoolean());
        Assert.False(result.GetProperty("written").GetBoolean());
        Assert.Equal("match", result.GetProperty("findings")[0].GetProperty("verdict").GetString());
        Assert.Equal(before, CorrelationFixtures.Sha256(path));
    }

    [Fact]
    public async Task AnUnmatchedVerdict_IsWritten_AndDraftChangesetDraftsNothingFromIt()
    {
        string path = _files.Write(CorrelationFixtures.Household());

        await Correlate("""{ "entries": [ { "id": "F-200", "verdict": "unmatched" } ] }""", paths: path);

        Assert.Equal("unmatched", CorrelationFixtures.Read(path)["verdict"]!.GetValue<string>());
        var drafted = await new DraftChangesetTool(_sessions.Open(CorrelationFixtures.Ged), new ToolGate()).HandleAsync(
            new DraftChangesetArguments(default, default, CorrelationFixtures.Paths(path), default, default), CancellationToken.None);
        Assert.Equal("every finding file is ruled unmatched, so there is nothing to draft.",
            drafted.StructuredContent!.Value.GetProperty("errors")[0].GetString());
    }

    [Fact]
    public async Task CautionsWithNoCommentaryAnywhere_AreACheck()
    {
        string path = _files.Write(CorrelationFixtures.Household());
        string edit = Edit("F-200", BindBoth).Replace("\"identity\":", "\"cautions\": \"The census gives his age as 51; his baptism implies 50.\", \"identity\":");

        var result = await Correlate(edit, paths: path);

        Assert.StartsWith("F-200: argument.cautions weighs a conflict", Assert.Single(result.GetProperty("checks").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task AnEntryNamingAPlaceholderTheDraftLacks_IsAFault()
    {
        string path = _files.Write(CorrelationFixtures.Household());

        var result = await Correlate(Edit("F-200", """, "bind": { "@NewI_ghost@": "@I2@" }"""), paths: path);

        Assert.Contains("F-200: bind @NewI_ghost@: the draft never names it.", result.GetProperty("errors").EnumerateArray().Select(e => e.GetString()));
    }

    /// <summary>A burial register read for Ezra's death, its date misread as the burial's and graded as high as the source allows.</summary>
    static JsonObject BurialRegister() => JsonNode.Parse("""
        {
          "draft": {
            "id": "F-300",
            "extract": "Larkspur burial register: Ezra Quillfeather died 3 March 1860, buried 8 March 1860.",
            "source": { "name": "Fictional Burial Register of Larkspur", "locator": "p. 9", "class": "original", "information": "primary" },
            "target": { "xref": "@I1@", "card": "enrich-death" },
            "facts": [ { "record": "@I1@", "fact": "DEAT", "date": "8 MAR 1860", "place": "Larkspur, Fictional County", "quay": 3 } ]
          },
          "meta": { "status": "new" }
        }
        """)!.AsObject();

    const string Correction = """
        { "entries": [ { "id": "F-300", "verdict": "match", "reason": "The register gives 3 March for the death; 8 March is the burial.",
          "factEdits": { "0": { "quay": 2, "date": "3 MAR 1860" } },
          "argumentEdits": { "anchors": { "0": { "class": "A1", "text": "The register names his widow Hannah." } } } } ] }
        """;

    [Fact]
    public async Task ACorrectionAfterReview_RegradesAFact_CorrectsItsDate_ReplacesOneAnchor_AndReturnsItsReason()
    {
        string path = _files.Write(BurialRegister());
        await Correlate(Edit("F-300", ""), paths: path);

        var result = await Correlate(Correction, force: true, paths: path);

        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        var file = CorrelationFixtures.Read(path);
        var fact = file["draft"]!["facts"]![0]!;
        Assert.Equal(2, fact["quay"]!.GetValue<int>());
        Assert.Equal("3 MAR 1860", fact["date"]!.GetValue<string>());
        Assert.Equal("A1", Assert.Single(file["argument"]!["anchors"]!.AsArray())!["class"]!.GetValue<string>());
        Assert.Equal("match_record surveyed the household.", file["argument"]!["identity"]!.GetValue<string>());
        Assert.Equal("The register gives 3 March for the death; 8 March is the burial.", result.GetProperty("findings")[0].GetProperty("reason").GetString());
    }

    [Fact]
    public async Task ACorrectionToAConsumedFinding_IsRefusedNamingItAndItsFirstChangeset_AndWritesNothing()
    {
        var finding = BurialRegister();
        finding["consumed"] = JsonNode.Parse("""[ { "on": "2026-12-17", "changeset": "a.changes.json", "report": null } ]""");
        string path = _files.Write(finding);
        string before = CorrelationFixtures.Sha256(path);

        var result = await Correlate(Correction, force: true, paths: path);

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.StartsWith("F-300: F-300 is consumed: changeset a.changes.json wrote its claims to the tree on 2026-12-17",
            Assert.Single(result.GetProperty("errors").EnumerateArray()).GetString());
        Assert.Equal(before, CorrelationFixtures.Sha256(path));
    }

    const string MisreadCorrection = """
        { "entries": [ { "id": "F-300", "verdict": "match", "reason": "The image reads my dwelling; the burial is the other register's.",
          "extractEdits": [ { "replace": "[?] dwelling", "with": "my dwelling" } ],
          "factEdits": { "1": null },
          "relationEdits": { "0": { "cites": { "0": { "commentary": "The second register names Hannah as his wife." } } } } } ] }
        """;

    [Fact]
    public async Task ACorrection_ReplacesAMisreadSpan_RemovesAFact_AndSetsACitesCommentary_ReturningTheReasonAndBothExtracts()
    {
        var cited = BurialRegister();
        cited["draft"]!["id"] = "F-301";
        _files.Write(cited);
        var finding = BurialRegister();
        var draft = finding["draft"]!.AsObject();
        string misread = "Larkspur burial register: Ezra Quillfeather of [?] dwelling died 3 March 1860, buried 8 March 1860.";
        draft["extract"] = misread;
        draft["facts"]!.AsArray().Add(JsonNode.Parse("""{ "record": "@I1@", "fact": "BURI", "date": "8 MAR 1860", "quay": 3 }"""));
        draft["relations"] = JsonNode.Parse("""[ { "kind": "spouse", "person": "@I1@", "spouse": "@I2@", "family": "@F1@", "quay": 3, "cites": [ { "finding": "F-301", "quay": 3 } ] } ]""");
        string path = _files.Write(finding);
        var first = await Correlate(Edit("F-300", ""), paths: path);
        Assert.True(first.GetProperty("success").GetBoolean(), first.ToString());

        var result = await Correlate(MisreadCorrection, force: true, paths: path);

        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        var written = CorrelationFixtures.Read(path)["draft"]!;
        string corrected = misread.Replace("[?] dwelling", "my dwelling");
        Assert.Equal(corrected, written["extract"]!.GetValue<string>());
        Assert.Equal(["DEAT"], written["facts"]!.AsArray().Select(f => f!["fact"]!.GetValue<string>()));
        Assert.Equal("The second register names Hannah as his wife.", written["relations"]![0]!["cites"]![0]!["commentary"]!.GetValue<string>());
        var outcome = result.GetProperty("findings")[0];
        Assert.Equal("The image reads my dwelling; the burial is the other register's.", outcome.GetProperty("reason").GetString());
        Assert.Equal((misread, corrected),
            (outcome.GetProperty("extract").GetProperty("before").GetString(), outcome.GetProperty("extract").GetProperty("after").GetString()));
    }

    [Fact]
    public async Task ACorrectionToALockedFinding_IsRefused_AndWritesNothing()
    {
        string path = _files.Write(BurialRegister());
        await Correlate(Edit("F-300", ""), paths: path);
        string before = CorrelationFixtures.Sha256(path);

        var result = await Correlate(Correction, force: true, locked: """["F-300"]""", paths: path);

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.StartsWith("F-300: the finding is locked", Assert.Single(result.GetProperty("errors").EnumerateArray()).GetString());
        Assert.Equal(before, CorrelationFixtures.Sha256(path));
    }

    [Fact]
    public void ACorrectionEntry_ConformsToTheCorrelationSchema_AndOneRestatingAndEditingTheArgumentDoesNot()
    {
        var schema = SchemaCatalogTests.Compile(GedFire.Schemas.SchemaCatalog.Correlation);
        string both = Correction.Replace("\"argumentEdits\"", $"\"argument\": {Argument}, \"argumentEdits\"");

        Assert.True(schema.Evaluate(CorrelationFixtures.Arg(Correction)).IsValid);
        Assert.True(schema.Evaluate(CorrelationFixtures.Arg(MisreadCorrection)).IsValid);
        Assert.False(schema.Evaluate(CorrelationFixtures.Arg(both)).IsValid);
    }

    [Theory]
    [InlineData(", \"reason\": \"From the research ledger.\"", "\"hits\": 41", true)]
    [InlineData("", "\"hits\": 41", false)]
    [InlineData(", \"reason\": \"From the research ledger.\"", "\"hits\": 0", false)]
    public void ASearchEntry_ConformsToTheCorrelationSchema_OnlyWithAReasonAndAHit(string reason, string hits, bool valid)
    {
        var schema = SchemaCatalogTests.Compile(GedFire.Schemas.SchemaCatalog.Correlation);
        string search = SearchFixture.Search.Replace("\"hits\": 41", hits);

        Assert.Equal(valid, schema.Evaluate(CorrelationFixtures.Arg(Edit("F-200", $", \"search\": {search}{reason}"))).IsValid);
    }

    [Fact]
    public async Task ACorrectedGradeTheSourceCannotSupport_IsRefusedAsValidateFindingRefusesIt()
    {
        var finding = BurialRegister();
        finding["draft"]!["source"]!["information"] = "secondary";
        finding["draft"]!["facts"]![0]!["quay"] = 2;
        string path = _files.Write(finding);
        await Correlate(Edit("F-300", ""), paths: path);
        string before = CorrelationFixtures.Sha256(path);

        var result = await Correlate("""{ "entries": [ { "id": "F-300", "verdict": "match", "factEdits": { "0": { "quay": 3 } } } ] }""", force: true, paths: path);

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Contains(result.GetProperty("errors").EnumerateArray(), e => e.GetString()!.Contains("quay"));
        Assert.Equal(before, CorrelationFixtures.Sha256(path));
    }

    /// <summary>A marriage register that gives the bride no surname, drafted with one: validate_finding warns (GEN533) and finds it valid.</summary>
    static JsonObject MarriageRegister() => JsonNode.Parse("""
        {
          "draft": {
            "id": "F-400",
            "extract": "Larkspur marriages, 1848: Silas Quillfeather and Orla, of this parish.",
            "source": { "name": "Fictional Marriage Register of Larkspur", "locator": "p. 14", "class": "original", "information": "primary" },
            "target": { "xref": "@I3@", "card": "new-spouse" },
            "people": [ { "xref": "@NewI_bride@", "name": "Orla /Brackenridge/", "sex": "F" } ],
            "relations": [ { "kind": "spouse", "person": "@I3@", "spouse": "@NewI_bride@", "family": "@NewF_1@", "quay": 2 } ]
          },
          "meta": { "status": "new" }
        }
        """)!.AsObject();

    static string Cautions(string id) =>
        $$"""{ "entries": [ { "id": "{{id}}", "verdict": "match", "argumentEdits": { "cautions": "The register is torn at the date." } } ] }""";

    [Fact]
    public async Task ACorrectionToAFindingThatKeepsAWarning_IsWritten_AndListsTheWarning()
    {
        string path = _files.Write(MarriageRegister());
        await Correlate(Edit("F-400", ""), paths: path);

        var result = await Correlate(Cautions("F-400"), force: true, paths: path);

        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        Assert.Equal("The register is torn at the date.", CorrelationFixtures.Read(path)["argument"]!["cautions"]!.GetValue<string>());
        var warning = Assert.Single(result.GetProperty("findings")[0].GetProperty("warnings").EnumerateArray());
        Assert.Equal("GEN533", warning.GetProperty("code").GetString());
        Assert.Equal("Warning", warning.GetProperty("severity").GetString());
        Assert.Contains("name \"Orla /Brackenridge/\"", warning.GetProperty("message").GetString());
    }

    [Fact]
    public async Task ACorrectionToAFindingThePolicyMakesInvalid_IsRefused_AndWritesNothing()
    {
        var finding = BurialRegister();
        finding["draft"]!["source"]!["locator"] = "lake/raw/burials-p9.jpg";
        string path = _files.Write(finding);
        await Correlate(Edit("F-300", ""), paths: path);
        string before = CorrelationFixtures.Sha256(path);
        var policy = ChangesetPolicy.Load(new MemoryStream("""{ "bannedPatterns": ["\\blake[\\\\/]raw[\\\\/]"] }"""u8.ToArray()));

        var result = await Correlate(Cautions("F-300"), force: true, policy: policy, paths: path);

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.StartsWith("F-300: ", Assert.Single(result.GetProperty("errors").EnumerateArray()).GetString());
        Assert.Equal(before, CorrelationFixtures.Sha256(path));
    }
}
