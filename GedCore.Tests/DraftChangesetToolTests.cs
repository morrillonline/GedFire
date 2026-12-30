using System.Text;
using System.Text.Json;
using GedCore.Policy;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

public class DraftChangesetToolTests : IDisposable
{
    readonly TempDocumentSessions _sessions = new();
    readonly string _dir;

    public DraftChangesetToolTests() => _dir = _sessions.NewFolder();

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
        0 @S1@ SOUR
        1 TITL Find a Grave
        0 TRLR
        """;

    const string Findings = """
        [ { "id": "F-1", "extract": "DEATH 26 Mar 2013",
            "source": { "name": "Find a Grave", "locator": "Memorial #1", "class": "derivative", "information": "primary" },
            "target": { "xref": "@I1@", "card": "enrich-death", "name": "Gladys Giedd" },
            "facts": [ { "record": "@I1@", "fact": "DEAT", "date": "26 Mar 2013", "place": "Rugby", "quay": 2 } ] } ]
        """;

    DraftChangesetTool Tool(ChangesetPolicy? policy = null) => new(_sessions.Open(Ged), new ToolGate(), policy);

    static JsonElement Arg(string? json) => json is null ? default : JsonDocument.Parse(json).RootElement.Clone();

    static JsonElement Structured(CallToolResult result) => result.StructuredContent!.Value;

    [Fact]
    public async Task ADraft_ReusesTheExistingSourceAndReturnsTheChangeset()
    {
        var result = await Tool().HandleAsync(Arg(Findings), Arg(null), default, CancellationToken.None);

        var structured = Structured(result);
        Assert.True(structured.GetProperty("success").GetBoolean());
        var op = structured.GetProperty("changeset").GetProperty("items")[0].GetProperty("ops")[0];
        Assert.Equal("@S1@", op.GetProperty("citations")[0].GetProperty("source").GetString());
        Assert.Equal("26 MAR 2013", op.GetProperty("date").GetString());
        Assert.Null(structured.GetProperty("writtenTo").GetString());
    }

    [Fact]
    public async Task EachDraftedCitation_NamesTheFindingItWasDraftedFrom()
    {
        var result = await Tool().HandleAsync(Arg(Findings), Arg(null), default, CancellationToken.None);

        var citation = Structured(result).GetProperty("changeset").GetProperty("items")[0].GetProperty("ops")[0].GetProperty("citations")[0];
        Assert.Equal(["F-1"], citation.GetProperty("findings").EnumerateArray().Select(f => f.GetString()));
    }

    [Fact]
    public async Task ADraft_IsAcceptedByTheDialectsReader()
    {
        var result = await Tool().HandleAsync(Arg(Findings), Arg(null), default, CancellationToken.None);

        var parsed = GedCore.Apply.Changeset.Parse(Structured(result).GetProperty("changeset").GetRawText());
        Assert.Single(parsed.Items);
    }

    [Fact]
    public async Task AFindingsSearch_IsCarriedUnchangedIntoTheFindingsTable_AndDraftsNoLine()
    {
        string search = SearchFixture.Search.Replace("\"Hannah Vale\"", "\" Hannah  Vale \"");
        var plain = Structured(await Tool().HandleAsync(Arg(Findings), Arg(null), default, CancellationToken.None)).GetProperty("changeset");
        var searched = Structured(await Tool().HandleAsync(Arg(SearchFixture.On(Findings, search)), Arg(null), default, CancellationToken.None)).GetProperty("changeset");

        Assert.Equal(plain.GetProperty("items").GetRawText(), searched.GetProperty("items").GetRawText());
        var entry = Assert.Single(searched.GetProperty("findings").EnumerateArray());
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(
            System.Text.Json.Nodes.JsonNode.Parse(search), System.Text.Json.Nodes.JsonNode.Parse(entry.GetProperty("search").GetRawText())));
        Assert.False(plain.GetProperty("findings")[0].TryGetProperty("search", out _));
        Assert.Empty(GedCore.Contract.ChangesetContract.Check(searched).Errors);
    }

    string WriteFile(string name, string content)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, content);
        return path;
    }

    string Death(string fact = "\"quay\": 2 }") =>
        WriteFile("F-1.json", "{ \"draft\": " + JsonDocument.Parse(Findings).RootElement[0].GetRawText().Replace("\"quay\": 2 }", fact) + " }");

    string DeadEnd() => WriteFile("F-dead.json", DeadEndFixture.File(source: "Fictional Rugby Register"));

    async Task<(JsonElement Result, byte[]? Written)> DraftFiles(string outName, params string[] paths)
    {
        string outPath = Path.Combine(_dir, outName);
        var result = Structured(await Tool().HandleAsync(
            new DraftChangesetArguments(default, default, Arg(JsonSerializer.Serialize(paths)), JsonSerializer.SerializeToElement(outPath), default),
            CancellationToken.None));
        return (result, File.Exists(outPath) ? File.ReadAllBytes(outPath) : null);
    }

    [Fact]
    public async Task AConsumedFinding_IsRefusedNamingItsIdAndFirstChangeset_AndNothingIsWritten()
    {
        string finding = WriteFile("F-1.json",
            "{ \"draft\": " + JsonDocument.Parse(Findings).RootElement[0].GetRawText() +
            ", \"consumed\": [ { \"on\": \"2026-12-17\", \"changeset\": \"a.changes.json\", \"report\": null } ] }");

        var (result, written) = await DraftFiles("out.json", finding);

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.StartsWith("F-1 is consumed: changeset a.changes.json wrote its claims to the tree on 2026-12-17",
            Assert.Single(result.GetProperty("errors").EnumerateArray()).GetString());
        Assert.Null(written);
    }

    [Fact]
    public async Task ADeadEndWithAFinding_DraftsTheFindingsChangesetAlone_ByteForByte_AndReportsOneDeadEndDecision()
    {
        string finding = Death();
        var (alone, aloneBytes) = await DraftFiles("alone.json", finding);
        var (withDeadEnd, withBytes) = await DraftFiles("with.json", finding, DeadEnd());

        Assert.True(withDeadEnd.GetProperty("success").GetBoolean(), withDeadEnd.ToString());
        Assert.Equal(aloneBytes, withBytes);
        var deadEnd = Assert.Single(withDeadEnd.GetProperty("decisions").EnumerateArray(), d => d.GetProperty("kind").GetString() == "dead-end");
        Assert.Equal(["F-dead"], deadEnd.GetProperty("findings").EnumerateArray().Select(f => f.GetString()));
        Assert.DoesNotContain(alone.GetProperty("decisions").EnumerateArray(), d => d.GetProperty("kind").GetString() == "dead-end");
    }

    [Fact]
    public async Task AFactCitingADeadEnd_IsRefusedNamingTheDeadEnd()
    {
        string finding = Death("\"quay\": 2, \"cites\": [ { \"finding\": \"F-dead\", \"quay\": 2 } ] }");
        DeadEnd();

        var (result, written) = await DraftFiles("cited.json", finding);

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Null(written);
        Assert.Contains(result.GetProperty("errors").EnumerateArray(), e => e.GetString()!.Contains(
            "finding \"F-dead\" is a dead end, a search that found nothing, which supports no fact, link or note and is never cited."));
    }

    [Fact]
    public async Task ANoteCitingADeadEnd_IsRefusedNamingTheDeadEnd()
    {
        string notesPath = WriteFile("notes.json", """
            { "notes": [ { "record": "@I1@", "text": "Gladys was not found at Rugby.", "cites": [ { "finding": "F-dead", "quay": 2 } ] } ] }
            """);
        DeadEnd();

        var result = Structured(await Tool().HandleAsync(
            new DraftChangesetArguments(default, default, default, default, default, NotesPath: JsonSerializer.SerializeToElement(notesPath)),
            CancellationToken.None));

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Contains(result.GetProperty("errors").EnumerateArray(), e => e.GetString()!.StartsWith(
            "notes[0].cites[0].finding \"F-dead\" is a dead end"));
    }

    [Fact]
    public async Task DeadEndsAlone_DraftNothing()
    {
        var (result, written) = await DraftFiles("nothing.json", DeadEnd());

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Null(written);
        Assert.Equal("every finding is a dead end, a search that found nothing, so there is nothing to draft.",
            Assert.Single(result.GetProperty("errors").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task ANewSpouseThePersonAlreadyHas_IsRefusedByTheDrafterAndReportedByCheckPlausibility()
    {
        const string document = """
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Gladys /Giedd/
            1 SEX F
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Hiram /Giedd/
            1 SEX M
            1 FAMS @F1@
            0 @F1@ FAM
            1 HUSB @I2@
            1 WIFE @I1@
            0 TRLR
            """;
        const string findings = """
            [{
              "id": "F-1", "extract": "wife of Hiram J. Giedd",
              "source": {"name": "Fictional register", "locator": "p. 1", "class": "original", "information": "primary"},
              "target": {"xref": "@I1@", "card": "new-spouse"},
              "people": [{"xref": "@NewI1@", "name": "Hiram J /Giedd/", "sex": "M"}],
              "relations": [{"kind": "spouse", "person": "@I1@", "spouse": "@NewI1@", "family": "@NewF1@", "quay": 2}]
            }]
            """;
        const string expected = "Hiram J Giedd (@NewI1@): Gladys Giedd (@I1@) already has the spouse Hiram Giedd (@I2@), the same name";
        string path = Path.Combine(_dir, "spouse.ged");
        File.WriteAllText(path, document);
        string changesetPath = Path.Combine(_dir, "spouse.json");
        File.WriteAllText(changesetPath, """
            { "items": [ { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Hiram J /Giedd/", "sex": "M" } ],
              "ops": [ { "op": "createOrUpdateSpouse", "person": "@I1@", "spouse": "@NewI1@", "family": "@NewF1@" } ] } ] }
            """);

        var draft = Structured(await new DraftChangesetTool(DocumentSession.Open(path), new ToolGate()).HandleAsync(Arg(findings), default, default, CancellationToken.None));
        var plausibility = Structured(await new CheckPlausibilityTool(path, new ToolGate()).HandleAsync(changesetPath, "all", CancellationToken.None));

        Assert.False(draft.GetProperty("success").GetBoolean());
        Assert.Contains(draft.GetProperty("errors").EnumerateArray(), e => e.GetString()!.StartsWith(expected));
        Assert.False(plausibility.GetProperty("success").GetBoolean());
        Assert.Contains(plausibility.GetProperty("errors").EnumerateArray(), e => e.GetString()!.StartsWith(expected));
    }

    [Fact]
    public async Task ABoundPersonRename_IsReportedByBothReviewToolsBeforeApplying()
    {
        const string document = """
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Betty /Test/
            1 SEX F
            0 @I2@ INDI
            1 NAME George /Example/
            1 SEX M
            0 TRLR
            """;
        const string findings = """
            [{
              "id": "F-1", "extract": "Joseph Example in a fictional register.",
              "source": {"name": "Fictional register", "locator": "p. 1", "class": "original", "information": "primary"},
              "target": {"xref": "@I1@"},
              "existingPeople": ["@I2@"],
              "facts": [{"record": "@I2@", "fact": "NAME", "value": "Joseph /Example/", "quay": 3}]
            }]
            """;
        string path = Path.Combine(_dir, "rename.ged");
        File.WriteAllText(path, document);
        byte[] before = File.ReadAllBytes(path);
        var draft = await new DraftChangesetTool(DocumentSession.Open(path), new ToolGate()).HandleAsync(Arg(findings), default, default, CancellationToken.None);
        Assert.True(Structured(draft).GetProperty("success").GetBoolean());
        string changesetPath = Path.Combine(_dir, "rename.json");
        File.WriteAllText(changesetPath, Structured(draft).GetProperty("changeset").GetRawText());
        var validation = await new ValidateChangesetTool(path, new ToolGate()).HandleAsync(changesetPath, "all", CancellationToken.None);
        var plausibility = await new CheckPlausibilityTool(path, new ToolGate()).HandleAsync(changesetPath, "all", CancellationToken.None);
        foreach (var review in new[] { validation, plausibility })
        {
            Assert.True(Structured(review).GetProperty("success").GetBoolean());
            Assert.Contains(Structured(review).GetProperty("log").EnumerateArray(),
                l => l.GetString()!.Contains("'George /Example/' → 'Joseph /Example/'"));
        }
        Assert.Equal(before, File.ReadAllBytes(path));
        var applied = await new ApplyChangesetTool(path, new ToolGate(), readOnly: false).HandleAsync(changesetPath, "all", CancellationToken.None);
        Assert.True(Structured(applied).GetProperty("success").GetBoolean());
        byte[] after = File.ReadAllBytes(path);
        var repeated = await new ApplyChangesetTool(path, new ToolGate(), readOnly: false).HandleAsync(changesetPath, "all", CancellationToken.None);
        Assert.True(Structured(repeated).GetProperty("success").GetBoolean());
        Assert.Equal(after, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task OutPath_WritesTheChangesetToANewFile()
    {
        string path = Path.Combine(_dir, "out.json");

        var result = await Tool().HandleAsync(Arg(Findings), Arg(JsonSerializer.Serialize(path)), default, CancellationToken.None);

        Assert.Equal(path, Structured(result).GetProperty("writtenTo").GetString());
        Assert.Contains("createOrUpdateVital", File.ReadAllText(path));
    }

    [Fact]
    public async Task OutPath_NeverOverwritesAnExistingFile()
    {
        string path = Path.Combine(_dir, "existing.json");
        File.WriteAllText(path, "keep me");

        var result = await Tool().HandleAsync(Arg(Findings), Arg(JsonSerializer.Serialize(path)), default, CancellationToken.None);

        var structured = Structured(result);
        Assert.False(structured.GetProperty("success").GetBoolean());
        Assert.Contains("already exists", structured.GetProperty("errors")[0].GetString());
        Assert.Equal("keep me", File.ReadAllText(path));
    }

    const string MarriedOnPersonGed = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Gladys /Giedd/
        1 SEX F
        1 MARR
        2 DATE 4 MAY 1901
        2 PLAC Elmford
        0 @S1@ SOUR
        1 TITL Find a Grave
        0 TRLR
        """;

    static string MarriageFinding(string date, string? withdraw = null) => $$"""
        [ { "id": "F-1", "extract": "Married 4 May 1901 at Elmford",
            "source": { "name": "Find a Grave", "locator": "Memorial #1", "class": "derivative", "information": "primary" },
            "target": { "xref": "@I1@" },
            "facts": [ { "record": "@I1@", "fact": "MARR", "date": "{{date}}", "place": "Elmford", "quay": 2
                         {{(withdraw is null ? "" : $", \"withdraw\": \"{withdraw}\"")}} } ] } ]
        """;

    [Fact]
    public async Task AFamilyEventOnAPerson_IsRefused_NamingThePath()
    {
        var result = Structured(await Tool().HandleAsync(Arg(MarriageFinding("4 May 1901")), Arg(null), default, CancellationToken.None));

        Assert.False(result.GetProperty("success").GetBoolean());
        string error = Assert.Single(result.GetProperty("errors").EnumerateArray()).GetString()!;
        Assert.StartsWith("findings[0].facts[0].record @I1@ is a person, but MARR is a family event", error);
        Assert.Contains("couple's family", error);
    }

    [Fact]
    public async Task WithdrawingAFamilyEventHeldOnAPerson_DraftsADeleteThatValidates()
    {
        string path = Path.Combine(_dir, "married-on-person.ged");
        File.WriteAllText(path, MarriedOnPersonGed);

        var draft = Structured(await new DraftChangesetTool(DocumentSession.Open(path), new ToolGate()).HandleAsync(
            Arg(MarriageFinding("4 May 1901", "a marriage belongs on the family")), default, default, CancellationToken.None));

        Assert.True(draft.GetProperty("success").GetBoolean(), draft.ToString());
        var op = Assert.Single(draft.GetProperty("changeset").GetProperty("items")[0].GetProperty("ops").EnumerateArray());
        Assert.Equal("deleteVital", op.GetProperty("op").GetString());
        Assert.Equal("MARR", op.GetProperty("fact").GetString());
        Assert.Equal("4 MAY 1901", op.GetProperty("match").GetProperty("date").GetString());
        string changesetPath = Path.Combine(_dir, "withdraw-marr.json");
        File.WriteAllText(changesetPath, draft.GetProperty("changeset").GetRawText());
        var validation = Structured(await new ValidateChangesetTool(path, new ToolGate()).HandleAsync(changesetPath, "all", CancellationToken.None));
        Assert.True(validation.GetProperty("success").GetBoolean(), validation.ToString());
        Assert.Contains(validation.GetProperty("log").EnumerateArray(), l => l.GetString()!.Contains("deleteVital MARR on @I1@: deleted"));
    }

    [Fact]
    public async Task WithdrawingAFamilyEventOnADateThePersonDoesNotHold_StaysOpen()
    {
        var result = Structured(await new DraftChangesetTool(_sessions.Open(MarriedOnPersonGed), new ToolGate()).HandleAsync(
            Arg(MarriageFinding("9 Jun 1902", "a marriage belongs on the family")), Arg(null), default, CancellationToken.None));

        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
        Assert.Empty(result.GetProperty("changeset").GetProperty("items")[0].GetProperty("ops").EnumerateArray());
        Assert.Contains(result.GetProperty("decisions").EnumerateArray(), d =>
            d.GetProperty("kind").GetString() == "open" && d.GetProperty("detail").GetString()!.Contains("holds no MARR (9 JUN 1902"));
    }

    [Fact]
    public async Task ADraftWithErrors_IsNotWritten()
    {
        string path = Path.Combine(_dir, "bad.json");
        string tooHigh = Findings.Replace("\"quay\": 2", "\"quay\": 3");

        var result = await Tool().HandleAsync(Arg(tooHigh), Arg(JsonSerializer.Serialize(path)), default, CancellationToken.None);

        Assert.False(Structured(result).GetProperty("success").GetBoolean());
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task AMalformedFinding_IsRejectedByFieldPath()
    {
        var result = await Tool().HandleAsync(Arg("""[ { "id": "F-1" } ]"""), Arg(null), default, CancellationToken.None);

        var errors = Structured(result).GetProperty("errors").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains("findings[0].extract is required.", errors);
        Assert.Equal(JsonValueKind.Null, Structured(result).GetProperty("changeset").ValueKind);
    }

    [Fact]
    public async Task ATargetNameThatDiffersFromTheDocument_IsRefused()
    {
        string wrong = Findings.Replace("Gladys Giedd", "Gladis Giedd");

        var result = await Tool().HandleAsync(Arg(wrong), Arg(null), default, CancellationToken.None);

        Assert.Contains("findings[0].target.name", Structured(result).GetProperty("errors")[0].GetString());
    }

    [Fact]
    public async Task TheServersPolicy_IsAppliedToTheDraft()
    {
        var policy = ChangesetPolicy.Load(new MemoryStream(Encoding.UTF8.GetBytes(
            """{ "deathPlaceEvidence": "\\bburied\\b" }""")));

        var structured = Structured(await Tool(policy).HandleAsync(Arg(Findings), Arg(null), default, CancellationToken.None));

        Assert.False(structured.GetProperty("success").GetBoolean());
        Assert.Contains(structured.GetProperty("errors").EnumerateArray(), e => e.GetString()!.StartsWith("policy:"));
    }

    [Fact]
    public async Task InputPath_DraftsTheFindingsSavedInAFile()
    {
        string input = Path.Combine(_dir, "draft-input.json");
        File.WriteAllText(input, "{ \"findings\": " + Findings + " }");

        var result = await Tool().HandleAsync(default, Arg(JsonSerializer.Serialize(input)), default, default, CancellationToken.None);

        var structured = Structured(result);
        Assert.True(structured.GetProperty("success").GetBoolean());
        Assert.Equal("@S1@", structured.GetProperty("changeset").GetProperty("items")[0].GetProperty("ops")[0]
            .GetProperty("citations")[0].GetProperty("source").GetString());
    }

    [Fact]
    public async Task FindingsAndInputPathTogether_AreRefused()
    {
        var result = await Tool().HandleAsync(Arg(Findings), Arg("\"draft-input.json\""), default, default, CancellationToken.None);

        Assert.True(result.IsError);
    }

    [Fact]
    public async Task AnInputPathFileWithoutFindings_IsRefusedByName()
    {
        string input = Path.Combine(_dir, "bad-input.json");
        File.WriteAllText(input, "{ \"cards\": [] }");

        var result = await Tool().HandleAsync(default, Arg(JsonSerializer.Serialize(input)), default, default, CancellationToken.None);

        Assert.True(result.IsError);
    }

    [Fact]
    public async Task AMoveFromAFamilyThatDoesNotListTheChild_IsRefusedAgainstTheDocument()
    {
        const string family = """
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Gladys /Giedd/
            1 FAMC @F1@
            0 @I2@ INDI
            1 NAME Hiram /Giedd/
            1 FAMS @F1@
            0 @F1@ FAM
            1 HUSB @I2@
            1 CHIL @I1@
            0 @F2@ FAM
            1 HUSB @I2@
            0 @F3@ FAM
            1 HUSB @I2@
            0 TRLR
            """;
        string finding(string from) => $$"""
            [ { "id": "F-1", "extract": "daughter of Hiram",
                "source": { "name": "Find a Grave", "locator": "Memorial #1", "class": "derivative", "information": "primary" },
                "target": { "xref": "@I1@" },
                "relations": [ { "kind": "child", "family": "@F2@", "child": "@I1@", "from": "{{from}}", "quay": 2 } ] } ]
            """;
        var tool = new DraftChangesetTool(_sessions.Open(family), new ToolGate());

        var moved = Structured(await tool.HandleAsync(Arg(finding("@F1@")), Arg(null), default, CancellationToken.None));
        var refused = Structured(await tool.HandleAsync(Arg(finding("@F3@")), Arg(null), default, CancellationToken.None));

        Assert.True(moved.GetProperty("success").GetBoolean());
        Assert.False(refused.GetProperty("success").GetBoolean());
        Assert.Contains("is not a child of @F3@", refused.GetProperty("errors")[0].GetString());
    }

    static string FindingFile(string id) => $$"""
        { "draft": { "id": "{{id}}", "extract": "DEATH 26 Mar 2013",
            "source": { "name": "Find a Grave", "locator": "Memorial #{{id}}", "class": "derivative", "information": "primary" },
            "target": { "xref": "@I1@", "card": "enrich-death" },
            "facts": [ { "record": "@I1@", "fact": "DEAT", "date": "26 Mar 2013", "place": "Rugby", "quay": 2 } ],
            "people": [], "relations": [] },
          "draftGaps": [] }
        """;

    string WriteFinding(string name, string content)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, content);
        return path;
    }

    static DraftChangesetArguments Paths(params string[] paths) =>
        new(default, default, Arg(JsonSerializer.Serialize(paths)), default, default);

    const string TwoNotes = """
        [ { "record": "@I1@", "text": "She died in Rugby.", "cites": [ { "finding": "F-1", "quay": 2 } ] },
          { "record": "@I1@", "text": "She was buried in Rugby.\n\nHer stone stands by the chapel.", "cites": [ { "finding": "F-2", "quay": 2 } ] } ]
        """;

    static List<JsonElement> NoteOps(JsonElement structured) =>
        [.. structured.GetProperty("changeset").GetProperty("items").EnumerateArray()
            .SelectMany(i => i.GetProperty("ops").EnumerateArray()).Where(o => o.GetProperty("op").GetString() == "createOrUpdateNote")];

    [Fact]
    public async Task FindingPaths_CompileTheFindingFilesAsOneSet_AndEachNoteStaysItsOwnNote()
    {
        string one = WriteFinding("F-1.json", FindingFile("F-1"));
        string two = WriteFinding("F-2.json", FindingFile("F-2"));

        var result = await Tool().HandleAsync(Paths(one, two) with { Notes = Arg(TwoNotes) }, CancellationToken.None);

        var structured = Structured(result);
        Assert.True(structured.GetProperty("success").GetBoolean(), structured.GetRawText());
        var notes = NoteOps(structured);
        Assert.Equal(["She died in Rugby.", "She was buried in Rugby.\n\nHer stone stands by the chapel."], notes.Select(n => n.GetProperty("text").GetString()));
        Assert.Equal(["Memorial #F-1", "Memorial #F-2"], notes.Select(n => Assert.Single(n.GetProperty("citations").EnumerateArray()).GetProperty("page").GetString()));
    }

    [Fact]
    public async Task ABiographyFindingFile_IsDraftedWithTheNoteCitingIt_AndRefusedByFileWithoutOne()
    {
        string path = WriteFinding("F-3.json", """
            { "draft": { "id": "F-3", "purpose": "biography", "extract": "Gladys kept the Rugby post office.",
                "source": { "name": "Fictional Rugby History", "locator": "p. 41", "class": "authored", "information": "secondary" },
                "target": { "xref": "@I1@", "card": "Biography" } } }
            """);
        const string note = """[ { "record": "@I1@", "text": "She kept the post office.", "cites": [ { "finding": "F-3", "quay": 1 } ] } ]""";

        var drafted = Structured(await Tool().HandleAsync(Paths(path) with { Notes = Arg(note) }, CancellationToken.None));
        var refused = Structured(await Tool().HandleAsync(Paths(path), CancellationToken.None));

        Assert.True(drafted.GetProperty("success").GetBoolean(), drafted.GetRawText());
        Assert.Equal("She kept the post office.", Assert.Single(NoteOps(drafted)).GetProperty("text").GetString());
        Assert.False(refused.GetProperty("success").GetBoolean());
        Assert.Equal($"{path} (findings[0]) has purpose \"biography\", but no note entry cites finding \"F-3\".",
            Assert.Single(refused.GetProperty("errors").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task NotesPath_DraftsANoteCitingAFindingStagedBesideIt_WithoutDraftingThatFinding()
    {
        WriteFinding("F-2.json", FindingFile("F-2"));
        string notesPath = WriteFinding("notes.json", """
            { "notes": [ { "record": "@I1@", "text": "She was buried in Rugby.", "cites": [ { "finding": "F-2", "quay": 2 } ] } ] }
            """);

        var result = await Tool().HandleAsync(
            new DraftChangesetArguments(default, default, default, default, default, NotesPath: Arg(JsonSerializer.Serialize(notesPath))), CancellationToken.None);

        var structured = Structured(result);
        Assert.True(structured.GetProperty("success").GetBoolean(), structured.GetRawText());
        var item = Assert.Single(structured.GetProperty("changeset").GetProperty("items").EnumerateArray());
        Assert.Equal("@I1@ Gladys Giedd Biography", item.GetProperty("target").GetString());
        Assert.Equal("createOrUpdateNote", Assert.Single(item.GetProperty("ops").EnumerateArray()).GetProperty("op").GetString());
        var cited = Assert.Single(structured.GetProperty("changeset").GetProperty("findings").EnumerateArray());
        Assert.False(cited.TryGetProperty("item", out _));
    }

    [Fact]
    public async Task Media_AloneDraftsAMediaItem_AndAMalformedEntryIsRefusedByPath()
    {
        const string media = """
            [ { "xref": "@NewM1@", "title": "Rugby churchyard",
                "files": [ { "path": "https://example.org/rugby.jpg", "mediaType": "image/jpeg" } ],
                "attachTo": [ { "person": "@I1@" } ] } ]
            """;

        var drafted = Structured(await Tool().HandleAsync(
            new DraftChangesetArguments(default, default, default, default, default, Media: Arg(media)), CancellationToken.None));
        var refused = Structured(await Tool().HandleAsync(
            new DraftChangesetArguments(default, default, default, default, default, Media: Arg("""[ { "xref": "@NewM1@" } ]""")), CancellationToken.None));

        Assert.True(drafted.GetProperty("success").GetBoolean(), drafted.GetRawText());
        var item = Assert.Single(drafted.GetProperty("changeset").GetProperty("items").EnumerateArray());
        Assert.Equal("@NewM1@ media: Rugby churchyard", item.GetProperty("target").GetString());
        Assert.Equal("createOrUpdateMedia", Assert.Single(item.GetProperty("ops").EnumerateArray()).GetProperty("op").GetString());
        Assert.StartsWith("media[0].files is required", Assert.Single(refused.GetProperty("errors").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task NotesAndNotesPathTogether_AreRefused()
    {
        var result = await Tool().HandleAsync(
            new DraftChangesetArguments(Arg(Findings), default, default, default, default, Notes: Arg(TwoNotes), NotesPath: Arg("\"notes.json\"")),
            CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains("give notes or notesPath, not both.", string.Join(" ", result.Content.OfType<TextContentBlock>().Select(c => c.Text)));
    }

    [Fact]
    public async Task FindingPaths_ADraftGapsFileIsReportedAndNothingIsDrafted()
    {
        string ready = WriteFinding("F-1.json", FindingFile("F-1"));
        string gap = WriteFinding("F-2.json", FindingFile("F-2").Replace("\"draftGaps\": []", "\"draftGaps\": [\"needsSex: Mary\"]"));

        var result = await Tool().HandleAsync(Paths(ready, gap), CancellationToken.None);

        var structured = Structured(result);
        Assert.False(structured.GetProperty("success").GetBoolean());
        Assert.Equal(JsonValueKind.Null, structured.GetProperty("changeset").ValueKind);
        Assert.Contains("F-2.json has draftGaps: needsSex: Mary", structured.GetProperty("errors")[0].GetString());
    }

    [Fact]
    public async Task FindingPaths_EveryUnreadyFileIsReported()
    {
        string noDraft = WriteFinding("a.json", """{ "meta": {} }""");
        string missing = Path.Combine(_dir, "missing.json");

        var result = await Tool().HandleAsync(Paths(noDraft, missing), CancellationToken.None);

        var errors = Structured(result).GetProperty("errors").EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.Equal(2, errors.Count);
        Assert.Contains("a.json has no draft", errors[0]);
        Assert.Contains("missing.json could not be read", errors[1]);
    }

    [Fact]
    public async Task FindingPathsWithFindings_IsRefused()
    {
        var result = await Tool().HandleAsync(
            new DraftChangesetArguments(Arg(Findings), default, Arg("[\"x.json\"]"), default, default), CancellationToken.None);

        Assert.True(result.IsError);
    }

    [Fact]
    public async Task AnEmptyFindingPaths_IsRefused()
    {
        var result = await Tool().HandleAsync(
            new DraftChangesetArguments(default, default, Arg("[]"), default, default), CancellationToken.None);

        Assert.False(Structured(result).GetProperty("success").GetBoolean());
    }

    [Fact]
    public async Task FindingPaths_TheCallersMetaNeverReachesTheChangeset()
    {
        string path = WriteFinding("F-100.json", FindingFixtures.Read("F-100.json"));

        var structured = Structured(await Tool().HandleAsync(Paths(path), CancellationToken.None));

        Assert.True(structured.GetProperty("success").GetBoolean(), structured.GetRawText());
        Assert.DoesNotContain(structured.GetProperty("decisions").EnumerateArray(), d => d.GetProperty("kind").GetString() == "open");
        string changeset = structured.GetProperty("changeset").GetRawText();
        Assert.DoesNotContain("meta", changeset);
        Assert.DoesNotContain("anything", changeset);
    }

    [Theory]
    [InlineData("persons", "[]")]
    [InlineData("correlation", "{ \"kind\": \"park\" }")]
    [InlineData("status", "\"new\"")]
    public async Task FindingPaths_AnUnknownTopLevelKeyIsRefusedByName(string key, string value)
    {
        string path = WriteFinding("F-1.json", FindingFile("F-1").TrimEnd().TrimEnd('}') + $", \"{key}\": {value} }}");

        var structured = Structured(await Tool().HandleAsync(Paths(path), CancellationToken.None));

        Assert.False(structured.GetProperty("success").GetBoolean());
        Assert.StartsWith($"{path}: \"{key}\" is not a finding-file key", structured.GetProperty("errors")[0].GetString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FindingPaths_EachFindingsEntryTracesBackToItsFile(bool withArgument)
    {
        using var source = JsonDocument.Parse(FindingFixtures.Read("F-100.json"));
        var file = System.Text.Json.Nodes.JsonNode.Parse(source.RootElement.GetRawText())!.AsObject();
        if (!withArgument) file.Remove("argument");
        string path = WriteFinding("F-100.json", file.ToJsonString());

        var structured = Structured(await Tool().HandleAsync(Paths(path), CancellationToken.None));

        var entry = structured.GetProperty("changeset").GetProperty("findings")[0];
        var draft = source.RootElement.GetProperty("draft");
        Assert.Equal(draft.GetProperty("id").GetString(), entry.GetProperty("id").GetString());
        Assert.Equal(draft.GetProperty("extract").GetString(), entry.GetProperty("extract").GetString());
        foreach (string field in new[] { "name", "locator", "class", "information" })
            Assert.Equal(draft.GetProperty("source").GetProperty(field).GetString(), entry.GetProperty("source").GetProperty(field).GetString());
        if (withArgument)
            Assert.True(JsonElement.DeepEquals(source.RootElement.GetProperty("argument"), entry.GetProperty("argument")));
        else
            Assert.False(entry.TryGetProperty("argument", out _));
    }

    [Fact]
    public async Task ABlankOutPath_IsRefused()
    {
        var result = await Tool().HandleAsync(Arg(Findings), Arg("\"  \""), default, CancellationToken.None);

        Assert.True(result.IsError);
    }

    [Fact]
    public async Task OutPath_ReplacesAnExistingFileWhenOverwriteIsTrue()
    {
        string path = Path.Combine(_dir, "stale.json");
        File.WriteAllText(path, "stale");

        var result = await Tool().HandleAsync(Arg(Findings), Arg(JsonSerializer.Serialize(path)), Arg("true"), CancellationToken.None);

        Assert.True(Structured(result).GetProperty("success").GetBoolean());
        Assert.Contains("createOrUpdateVital", File.ReadAllText(path));
    }

    [Fact]
    public async Task ANonBooleanOverwrite_IsRefused()
    {
        var result = await Tool().HandleAsync(Arg(Findings), Arg(null), Arg("\"yes\""), CancellationToken.None);

        Assert.True(result.IsError);
    }

    [Fact]
    public void TheOutputSchemaListsEveryDecisionKind()
    {
        using var schema = JsonDocument.Parse(DraftChangesetTool.OutputSchemaJson);

        var listed = schema.RootElement.GetProperty("properties").GetProperty("decisions").GetProperty("items")
            .GetProperty("properties").GetProperty("kind").GetProperty("enum").EnumerateArray().Select(k => k.GetString());

        Assert.Equal(GedCore.Drafting.DraftDecisionKinds.All.Order(), listed.Order());
    }

    [Fact]
    public async Task ADraftThatRestatesAnExistingCitation_ReturnsItsKeptCitationDecision()
    {
        string cited = Ged.Replace("1 SEX F", "1 SEX F\n1 DEAT\n2 DATE 1 JAN 2000\n2 SOUR @S1@\n3 PAGE Memorial #0");
        var tool = new DraftChangesetTool(_sessions.Open(cited), new ToolGate());

        var result = await tool.HandleAsync(Arg(Findings), Arg(null), default, CancellationToken.None);

        var kinds = Structured(result).GetProperty("decisions").EnumerateArray().Select(d => d.GetProperty("kind").GetString());
        Assert.Contains("kept-citation", kinds);
    }

    const string RichFindings = """
        [ { "id": "F-1", "extract": "Gladys Giedd, wife Mary, child Ann.",
            "source": { "name": "Find a Grave", "locator": "Memorial #1", "class": "derivative", "information": "primary" },
            "target": { "xref": "@I1@", "name": "Gladys Giedd" },
            "people": [ { "xref": "@NewI1@", "name": "Mary /Giedd/", "sex": "M" }, { "xref": "@NewI2@", "name": "Ann /Giedd/" } ],
            "relations": [
              { "kind": "spouse", "person": "@I1@", "spouse": "@NewI1@", "family": "@NewF1@", "quay": 2, "excerpt": "wife Mary", "notDuplicateOf": [ "@I1@" ] },
              { "kind": "child", "family": "@NewF1@", "child": "@NewI2@", "quay": 2, "excerpt": "child Ann" } ],
            "facts": [
              { "record": "@NewF1@", "fact": "MARR", "date": "1900", "quay": 2, "excerpt": "wife Mary" },
              { "record": "@I1@", "fact": "NAME", "value": "Gladys /Giedd/", "quay": 2 },
              { "record": "@I1@", "fact": "EVEN", "date": "1950", "quay": 2, "substructures": [ { "tag": "TYPE", "value": "Pension" } ] },
              { "record": "@I1@", "fact": "DEAT", "quay": 2, "citeOnly": true } ] } ]
        """;

    const string RichNotes = """[ { "record": "@I1@", "text": "A cited note.", "cites": [ { "finding": "F-1", "quay": 2 } ] } ]""";

    static DraftChangesetArguments Rich => new(Arg(RichFindings), default, default, default, default, Notes: Arg(RichNotes));

    [Fact]
    public async Task EveryNewInputField_ReachesTheChangesetThroughTheTool()
    {
        var result = await Tool().HandleAsync(Rich, CancellationToken.None);

        var structured = Structured(result);
        Assert.True(structured.GetProperty("success").GetBoolean(), structured.GetProperty("errors").GetRawText());
        var ops = structured.GetProperty("changeset").GetProperty("items")[0].GetProperty("ops").EnumerateArray().ToList();
        var verbs = ops.Select(o => o.GetProperty("op").GetString()).ToList();
        Assert.Contains("createOrUpdateSpouse", verbs);
        Assert.Contains("createOrUpdateChild", verbs);
        Assert.Contains("createOrUpdateCitation", verbs);
        Assert.Contains("createOrUpdateNote", verbs);
        Assert.Contains(ops, o => o.TryGetProperty("substructures", out _));
        Assert.Contains(ops, o => o.TryGetProperty("notDuplicateOf", out _));
        Assert.Contains(ops, o => o.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.String);
        var parsed = GedCore.Apply.Changeset.Parse(structured.GetProperty("changeset").GetRawText());
        Assert.Single(parsed.Items);
    }

    [Fact]
    public async Task TheDraftedChangeset_IsCanonical_AndTheChangesetSchemaAcceptsIt()
    {
        var result = await Tool().HandleAsync(Rich, CancellationToken.None);

        var changeset = Structured(result).GetProperty("changeset");
        Assert.False(changeset.TryGetProperty("schemaVersion", out _));
        Assert.Empty(GedCore.Apply.Changeset.Read(changeset.GetRawText()).Errors);
        var evaluation = SchemaCatalogTests.Compile(GedFire.Schemas.SchemaCatalog.Changeset)
            .Evaluate(changeset, new Json.Schema.EvaluationOptions { OutputFormat = Json.Schema.OutputFormat.List });
        Assert.True(evaluation.IsValid, string.Join("\n", (evaluation.Details ?? []).Where(d => d.Errors is not null)
            .SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation} {d.EvaluationPath}: {e.Value}"))));
    }

    [Fact]
    public async Task TheDraftedChangeset_PassesTheChangesetSchema_AndValidatesAndAppliesClean()
    {
        string path = Path.Combine(_dir, "drafted.ged");
        File.WriteAllText(path, Ged);
        var result = await new DraftChangesetTool(DocumentSession.Open(path), new ToolGate())
            .HandleAsync(Arg(Findings), Arg(null), default, CancellationToken.None);
        var changeset = Structured(result).GetProperty("changeset");
        string changesetPath = Path.Combine(_dir, "drafted.json");
        File.WriteAllText(changesetPath, changeset.GetRawText());

        Assert.True(SchemaCatalogTests.Compile(GedFire.Schemas.SchemaCatalog.Changeset).Evaluate(changeset).IsValid);
        var validated = Structured(await new ValidateChangesetTool(path, new ToolGate()).HandleAsync(changesetPath, "all", CancellationToken.None));
        var applied = Structured(await new ApplyChangesetTool(path, new ToolGate(), readOnly: false).HandleAsync(changesetPath, "all", CancellationToken.None));
        foreach (var run in new[] { validated, applied })
        {
            Assert.True(run.GetProperty("success").GetBoolean(), string.Join("; ", run.GetProperty("errors").EnumerateArray()));
            Assert.Empty(run.GetProperty("errors").EnumerateArray());
            Assert.False(run.TryGetProperty("warnings", out _));
        }
    }

    [Fact]
    public async Task OutPath_ThatIsNotAJsonFile_IsRefusedNamingTheField()
    {
        var result = await Tool().HandleAsync(Arg(Findings), Arg(JsonSerializer.Serialize(Path.Combine(_dir, "out.txt"))), default, CancellationToken.None);

        Assert.True(result.IsError);
        Assert.StartsWith("outPath", ((TextContentBlock)result.Content[0]).Text);
        Assert.Contains("must be a .json file", ((TextContentBlock)result.Content[0]).Text);
    }

    [Fact]
    public async Task FindingPaths_AFileOutsideTheGedcomsFolder_IsRefusedNamingTheEntry()
    {
        string outside = Path.Combine(Path.GetTempPath(), "gedfire-elsewhere", "F-100.json");

        var result = await Tool().HandleAsync(
            new DraftChangesetArguments(default, default, Arg(JsonSerializer.Serialize(new[] { outside })), default, default), CancellationToken.None);

        string error = Structured(result).GetProperty("errors")[0].GetString()!;
        Assert.StartsWith("findingPaths[0]", error);
        Assert.Contains("is outside", error);
    }

    [Fact]
    public async Task AFactCitingAFindingFiledUnderAnotherPerson_ReadsItFromThatFolder()
    {
        string own = Directory.CreateDirectory(Path.Combine(_dir, "findings", "I1-a")).FullName;
        string other = Directory.CreateDirectory(Path.Combine(_dir, "findings", "I2-b")).FullName;
        File.WriteAllText(Path.Combine(own, "F-1.json"), FindingFile("F-1").Replace("\"quay\": 2 } ]", "\"quay\": 2, \"cites\": [ { \"finding\": \"F-2\", \"quay\": 2 } ] } ]"));
        File.WriteAllText(Path.Combine(other, "F-2.json"), FindingFile("F-2"));

        var result = await Tool().HandleAsync(Paths(Path.Combine(own, "F-1.json")), CancellationToken.None);

        var structured = Structured(result);
        Assert.True(structured.GetProperty("success").GetBoolean(), structured.GetRawText());
        var op = structured.GetProperty("changeset").GetProperty("items")[0].GetProperty("ops")[0];
        Assert.Equal(["Memorial #F-1", "Memorial #F-2"], op.GetProperty("citations").EnumerateArray().Select(c => c.GetProperty("page").GetString()));
    }
}
