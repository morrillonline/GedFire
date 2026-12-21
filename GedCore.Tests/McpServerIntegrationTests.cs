using System.Text.Json;
using System.Text.Json.Nodes;

namespace GedCore.Tests;

// Subprocess integration tests: launch the packed `gedfire mcp` command
// against a synthetic GEDCOM and drive it over real stdio, the way an
// actual MCP client would.
public class McpServerIntegrationTests : IDisposable
{
    static readonly TimeSpan ShortTimeout = TimeSpan.FromSeconds(15);

    readonly string _dir = Directory.CreateTempSubdirectory("gedfire-mcp-integration-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    string WriteGed(string personName = "Frederick /Morrill/", string sex = "M")
    {
        string path = Path.Combine(_dir, "test.ged");
        File.WriteAllText(path, $"""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME {personName}
            1 SEX {sex}
            1 BIRT
            2 DATE 12 MAR 1841
            2 PLAC Gorham, Maine
            0 TRLR

            """);
        return path;
    }

    // -------------------------------------------------------------------
    // Startup errors
    // -------------------------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task MissingInputArgument_WithoutProjectDir_Exits1WithUsageAndEmptyStdout(string? projectDir)
    {
        var (exitCode, stdout, stderr) = await McpStdioTestClient.RunToCompletionAsync(
            ShortTimeout, ProjectDir(projectDir), workingDirectory: null, "mcp");

        Assert.Equal(1, exitCode);
        Assert.Equal("", stdout);
        Assert.Contains("Usage: gedfire mcp", stderr);
        Assert.Contains("--input was not given and CLAUDE_PROJECT_DIR is not set.", stderr);
    }

    [Fact]
    public async Task MissingInputArgument_NeverServesTheWorkingFoldersTree()
    {
        string tree = Path.Combine(_dir, "master.ged");
        File.Copy(WriteGed(), tree);
        byte[] before = File.ReadAllBytes(tree);

        var (exitCode, stdout, stderr) = await McpStdioTestClient.RunToCompletionAsync(
            ShortTimeout, ProjectDir(null), workingDirectory: _dir, "mcp");

        Assert.Equal(1, exitCode);
        Assert.Equal("", stdout);
        Assert.Contains("CLAUDE_PROJECT_DIR is not set", stderr);
        Assert.Equal(before, File.ReadAllBytes(tree));
    }

    [Fact]
    public async Task MissingInputArgument_ServesMasterGedInTheProjectDir()
    {
        File.Copy(WriteGed(), Path.Combine(_dir, "master.ged"));
        await using var client = McpStdioTestClient.StartWith(ProjectDir(_dir));
        await client.InitializeAsync(ShortTimeout);

        var stats = await CallTool(client, "get_document_stats", "{}");
        Assert.Equal(1, stats.GetProperty("personCount").GetInt32());
    }

    [Fact]
    public async Task MissingInputArgument_WithAnEmptyProjectDir_StartsOnANewMasterGed()
    {
        await using var client = McpStdioTestClient.StartWith(ProjectDir(_dir));
        await client.InitializeAsync(ShortTimeout);

        var stats = await CallTool(client, "get_document_stats", "{}");
        Assert.Equal(0, stats.GetProperty("personCount").GetInt32());
        Assert.True(File.Exists(Path.Combine(_dir, "master.ged")));
    }

    [Fact]
    public async Task InputArgument_WinsOverTheProjectDir()
    {
        string projectDir = Directory.CreateDirectory(Path.Combine(_dir, "a")).FullName;
        await using var client = McpStdioTestClient.StartWith(ProjectDir(projectDir), "--input", WriteGed());
        await client.InitializeAsync(ShortTimeout);

        var stats = await CallTool(client, "get_document_stats", "{}");
        Assert.Equal(1, stats.GetProperty("personCount").GetInt32());
        Assert.Empty(Directory.EnumerateFileSystemEntries(projectDir));
    }

    [Fact]
    public async Task ProjectDirServer_UnderReadOnly_RefusesApplyChangeset()
    {
        string tree = Path.Combine(_dir, "master.ged");
        File.Copy(WriteGed(), tree);
        byte[] before = File.ReadAllBytes(tree);
        string changesetPath = WriteChangeset(AddNoteToI1Changeset);
        await using var client = McpStdioTestClient.StartWith(ProjectDir(_dir), "--read-only");
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "apply_changeset",
            arguments = new { changesetPath, items = "all" },
        }, ShortTimeout);

        var result = response.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Contains("--read-only", result.GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Equal(before, File.ReadAllBytes(tree));
    }

    static Dictionary<string, string?> ProjectDir(string? value) => new() { ["CLAUDE_PROJECT_DIR"] = value };

    [Fact]
    public async Task MissingInputFile_UnderReadOnly_Exits1WithEmptyStdout()
    {
        string missing = Path.Combine(_dir, "does-not-exist.ged");
        var (exitCode, stdout, stderr) = await McpStdioTestClient.RunToCompletionAsync(
            ShortTimeout, "mcp", "--input", missing, "--read-only");

        Assert.Equal(1, exitCode);
        Assert.Equal("", stdout);
        Assert.Contains(missing, stderr);
        Assert.False(File.Exists(missing));
    }

    [Fact]
    public async Task MissingInputFile_StartsOnANewEmptyTree_ThatAChangesetGivesItsFirstPerson()
    {
        string tree = Path.Combine(_dir, "master.ged");
        await using var client = McpStdioTestClient.Start(tree);
        await client.InitializeAsync(ShortTimeout);

        var empty = await CallTool(client, "get_document_stats", "{}");
        Assert.Equal(0, empty.GetProperty("personCount").GetInt32());
        Assert.True(File.Exists(tree));

        string changeset = Path.Combine(_dir, "first-person.json");
        File.WriteAllText(changeset, """
            {
              "newSources": [ { "xref": "@NewS1@", "ops": [
                { "op": "createOrUpdateSource", "xref": "@NewS1@", "title": "Statement of the tree's owner" } ] } ],
              "items": [ { "item": 1,
                "people": [ { "xref": "@NewI1@", "name": "Sarah Jane /Ashby/", "sex": "F" } ],
                "ops": [
                  { "op": "createOrUpdatePerson", "person": "@NewI1@" },
                  { "op": "createOrUpdateVital", "record": "@NewI1@", "fact": "BIRT", "date": "1802",
                    "citations": [ { "source": "@NewS1@", "quay": 2 } ] } ] } ]
            }
            """);
        var applied = await CallTool(client, "apply_changeset",
            JsonSerializer.Serialize(new { changesetPath = changeset, items = "all" }));
        Assert.True(applied.GetProperty("success").GetBoolean(), applied.ToString());

        var stats = await CallTool(client, "get_document_stats", "{}");
        Assert.Equal(1, stats.GetProperty("personCount").GetInt32());
    }

    [Fact]
    public async Task UnparsableInputFile_Exits1WithEmptyStdout()
    {
        string path = Path.Combine(_dir, "garbage.ged");
        File.WriteAllBytes(path, [0x00, 0x01, 0x02, 0xFF, 0xFE, 0x00]);

        var (exitCode, stdout, _) = await McpStdioTestClient.RunToCompletionAsync(
            ShortTimeout, "mcp", "--input", path);

        Assert.Equal(1, exitCode);
        Assert.Equal("", stdout);
    }

    // -------------------------------------------------------------------
    // Protocol handshake and tool listing
    // -------------------------------------------------------------------

    [Fact]
    public async Task Initialize_ReturnsServerInfoAndDocumentScopeInstructions()
    {
        await using var client = McpStdioTestClient.Start(WriteGed());

        var response = await client.SendRequestAsync("initialize", new
        {
            protocolVersion = "2025-06-18",
            capabilities = new { },
            clientInfo = new { name = "test", version = "0.0.1" },
        }, ShortTimeout);

        var result = response.GetProperty("result");
        Assert.Equal("gedfire", result.GetProperty("serverInfo").GetProperty("name").GetString());
        string instructions = result.GetProperty("instructions").GetString()!;
        Assert.Contains("belongs only to", instructions);
        Assert.False(response.TryGetProperty("error", out _));
    }

    [Fact]
    public async Task ToolsList_AdvertisesAllToolsWithTruthfulReadOnlyAnnotations()
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/list", null, ShortTimeout);
        var tools = response.GetProperty("result").GetProperty("tools");
        Assert.Equal(23, tools.GetArrayLength());

        // The SDK's own McpServerPrimitiveCollection does not preserve the
        // alphabetical order this server registers tools in — confirmed
        // empirically, not assumed. Order within one process is covered
        // separately by ToolsList_IsDeterministicAcrossCalls; here only
        // membership is asserted.
        Assert.Equal(
            new HashSet<string> {
                "apply_changeset", "check_plausibility", "correlate_finding", "date_calc", "describe_changeset_ops", "describe_schemas",
                "draft_changeset", "draft_correlation", "draft_package", "find_person",
                "get_document_stats", "get_record", "get_records", "import_gedcom", "match_record", "price_cards", "research_brief", "select_targets",
                "strip_finding_quotations", "strip_page_paths", "validate_changeset", "validate_document", "validate_finding",
            },
            tools.EnumerateArray().Select(t => t.GetProperty("name").GetString()!).ToHashSet());

        // apply_changeset and import_gedcom are the tools on this server that write to the
        // file, so they are destructive, as is correlate_finding, which rewrites finding files.
        // draft_changeset can create new changeset files, draft_correlation a correlation edit,
        // draft_package a new proposal file, strip_finding_quotations and strip_page_paths a cleanup changeset (each replaces one only
        // with overwrite) and validate_finding a new finding file (never replacing one), so they are neither read-only nor destructive.
        // Every other tool — including validate_changeset, its dry-run twin — is read-only, non-destructive, and idempotent.
        foreach (var tool in tools.EnumerateArray())
        {
            string name = tool.GetProperty("name").GetString()!;
            bool isApply = name is "apply_changeset" or "import_gedcom" or "correlate_finding";
            bool isDraft = name is "draft_changeset" or "draft_correlation" or "draft_package" or "strip_finding_quotations" or "strip_page_paths"
                or "validate_finding";
            var annotations = tool.GetProperty("annotations");
            Assert.False(string.IsNullOrWhiteSpace(tool.GetProperty("title").GetString()), $"{name} has no title");
            Assert.Equal(tool.GetProperty("title").GetString(), annotations.GetProperty("title").GetString());
            Assert.Equal(!isApply && !isDraft, annotations.GetProperty("readOnlyHint").GetBoolean());
            Assert.Equal(isApply, annotations.GetProperty("destructiveHint").GetBoolean());
            Assert.Equal(!isApply && !isDraft && name != "select_targets", annotations.GetProperty("idempotentHint").GetBoolean());
            Assert.Equal("object", tool.GetProperty("inputSchema").GetProperty("type").GetString());
            Assert.True(tool.TryGetProperty("outputSchema", out _));
        }

        var dateCalc = tools.EnumerateArray().Single(t => t.GetProperty("name").GetString() == "date_calc");
        Assert.Contains("without reading", dateCalc.GetProperty("description").GetString());
    }

    [Fact]
    public async Task ToolsList_AdvertisesGetDocumentStatsWithEmptyInputSchema()
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/list", null, ShortTimeout);
        var tools = response.GetProperty("result").GetProperty("tools");
        var tool = tools.EnumerateArray().Single(t => t.GetProperty("name").GetString() == "get_document_stats");

        var annotations = tool.GetProperty("annotations");
        Assert.True(annotations.GetProperty("readOnlyHint").GetBoolean());
        Assert.False(annotations.GetProperty("destructiveHint").GetBoolean());
        Assert.True(annotations.GetProperty("idempotentHint").GetBoolean());

        var inputSchema = tool.GetProperty("inputSchema");
        Assert.Equal("object", inputSchema.GetProperty("type").GetString());
        Assert.Empty(inputSchema.GetProperty("properties").EnumerateObject());
        Assert.True(tool.TryGetProperty("outputSchema", out _));
    }

    [Fact]
    public async Task ToolsList_IsDeterministicAcrossCalls()
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        var first = await client.SendRequestAsync("tools/list", null, ShortTimeout);
        var second = await client.SendRequestAsync("tools/list", null, ShortTimeout);

        Assert.Equal(
            JsonSerializer.Serialize(first.GetProperty("result")),
            JsonSerializer.Serialize(second.GetProperty("result")));
    }

    // -------------------------------------------------------------------
    // tools/call
    // -------------------------------------------------------------------

    [Fact]
    public async Task ToolsCli_DiscoveryUsesTheLiveMcpSchemas()
    {
        await using var client = McpStdioTestClient.Start(WriteGed("Mara /Example/"));
        await client.InitializeAsync(ShortTimeout);
        var response = await client.SendRequestAsync("tools/list", null, ShortTimeout);
        var (exit, stdout, stderr) = await McpStdioTestClient.RunToCompletionAsync(ShortTimeout, "tools", "list");

        Assert.Equal(0, exit);
        Assert.Empty(stderr);
        using var actual = JsonDocument.Parse(stdout);
        var descriptions = actual.RootElement.GetProperty("tools").EnumerateArray().ToDictionary(t => t.GetProperty("name").GetString()!);
        var tools = response.GetProperty("result").GetProperty("tools");
        Assert.Equal(tools.GetArrayLength(), descriptions.Count);
        foreach (var tool in tools.EnumerateArray())
        {
            var description = descriptions[tool.GetProperty("name").GetString()!];
            foreach (string property in new[] { "description", "inputSchema", "outputSchema", "annotations" })
                Assert.True(JsonElement.DeepEquals(tool.GetProperty(property), description.GetProperty(property)));
        }
    }

    [Fact]
    public async Task ToolsCli_SchemaRefusalMatchesMcp()
    {
        string document = WriteGed("Mara /Example/");
        string argumentsPath = Path.Combine(_dir, "arguments.json");
        File.WriteAllText(argumentsPath, "{\"unknown\":true}");
        await using var client = McpStdioTestClient.Start(document);
        await client.InitializeAsync(ShortTimeout);
        var response = await client.SendRequestAsync("tools/call", new { name = "date_calc", arguments = new { unknown = true } }, ShortTimeout);
        var (exit, stdout, stderr) = await McpStdioTestClient.RunToCompletionAsync(ShortTimeout,
            "tools", "call", "date_calc", "--args", argumentsPath);

        Assert.Equal(1, exit);
        Assert.NotEmpty(stderr);
        using var actual = JsonDocument.Parse(stdout);
        Assert.True(JsonElement.DeepEquals(response.GetProperty("result"), actual.RootElement));
    }

    [Theory]
    [InlineData("date_calc", """{"operation":"normalize","date":"1 JAN 1800"}""")]
    [InlineData("find_person", """{"query":"Mara Example"}""")]
    [InlineData("get_records", """{"xrefs":["@I1@"]}""")]
    [InlineData("describe_changeset_ops", "{}")]
    public async Task ToolsCli_ReturnsTheSameStructuredResultAsMcp(string name, string arguments)
    {
        string document = WriteGed("Mara /Example/");
        string argumentsPath = Path.Combine(_dir, "arguments.json");
        File.WriteAllText(argumentsPath, arguments);
        await using var client = McpStdioTestClient.Start(document);
        await client.InitializeAsync(ShortTimeout);
        using var parsed = JsonDocument.Parse(arguments);

        var response = await client.SendRequestAsync("tools/call", new { name, arguments = parsed.RootElement }, ShortTimeout);
        var (exit, stdout, stderr) = await McpStdioTestClient.RunToCompletionAsync(ShortTimeout,
            "tools", "call", name, "--input", document, "--args", argumentsPath);

        Assert.Equal(0, exit);
        Assert.Empty(stderr);
        using var actual = JsonDocument.Parse(stdout);
        Assert.True(JsonElement.DeepEquals(response.GetProperty("result").GetProperty("structuredContent"), actual.RootElement));
    }

    [Fact]
    public async Task ToolsCall_DateCalc_ReturnsCanonicalStructuredResult()
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "date_calc",
            arguments = new
            {
                operation = "diff",
                from = "27 SEP 1777",
                to = "29 JAN 1841",
            },
        }, ShortTimeout);

        var result = response.GetProperty("result");
        Assert.False(result.GetProperty("isError").GetBoolean());
        var structured = result.GetProperty("structuredContent");
        Assert.Equal("diff", structured.GetProperty("operation").GetString());
        Assert.Equal(JsonValueKind.Null, structured.GetProperty("date").ValueKind);
        Assert.Equal("63y 4m 2d", structured.GetProperty("age").GetString());
    }

    [Theory]
    [InlineData("find_person", """{"nme": "Frederick Morrill"}""", "missing required parameter \"query\"; unrecognized parameter \"nme\"")]
    [InlineData("find_person", """{"query": "Frederick", "surname": "Morrill"}""", "unrecognized parameter \"surname\"")]
    [InlineData("get_document_stats", """{"verbose": true}""", "This tool takes no parameters.")]
    [InlineData("draft_package", """{}""", "missing required parameter")]
    public async Task ToolsCall_InvalidArguments_NamesTheParametersAndListsAcceptedOnes(
        string tool, string arguments, string expected)
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = tool,
            arguments = JsonDocument.Parse(arguments).RootElement,
        }, ShortTimeout);

        var result = response.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean());
        string text = result.GetProperty("content")[0].GetProperty("text").GetString()!;
        Assert.Contains(expected, text);
        Assert.StartsWith(tool + ":", text);
    }

    [Fact]
    public async Task ToolsCall_Success_UsesStructuredContentAndTextFallback()
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "find_person",
            arguments = new { query = "Frederick Morrill" },
        }, ShortTimeout);

        var result = response.GetProperty("result");
        Assert.False(result.TryGetProperty("isError", out var isErr) && isErr.GetBoolean());

        var structured = result.GetProperty("structuredContent");
        Assert.Equal("single", structured.GetProperty("matchType").GetString());
        Assert.Equal("@I1@", structured.GetProperty("person").GetProperty("xref").GetString());

        var content = result.GetProperty("content");
        Assert.Equal(1, content.GetArrayLength());
        Assert.Equal("text", content[0].GetProperty("type").GetString());
        using var textAsJson = JsonDocument.Parse(content[0].GetProperty("text").GetString()!);
        Assert.Equal(
            JsonSerializer.Serialize(structured),
            JsonSerializer.Serialize(textAsJson.RootElement));
    }

    [Fact]
    public async Task ToolsCall_BlankQuery_ReturnsIsErrorNotAProtocolFailure()
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "find_person",
            arguments = new { query = "   " },
        }, ShortTimeout);

        var result = response.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.False(response.TryGetProperty("error", out _)); // still a JSON-RPC success envelope
    }

    [Fact]
    public async Task ToolsCall_WithHints_NarrowsToTheHintedCandidate()
    {
        string path = Path.Combine(_dir, "two.ged");
        File.WriteAllText(path, """
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Frederick /Morrill/
            1 SEX M
            1 BIRT
            2 DATE 12 MAR 1841
            0 @I2@ INDI
            1 NAME Frederick /Morrill/
            1 SEX M
            1 BIRT
            2 DATE 12 MAR 1900
            0 TRLR

            """);

        await using var client = McpStdioTestClient.Start(path);
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "find_person",
            arguments = new { query = "Frederick Morrill", hints = new { birth = new { year = 1841 } } },
        }, ShortTimeout);

        var structured = response.GetProperty("result").GetProperty("structuredContent");
        Assert.Equal("single", structured.GetProperty("matchType").GetString());
        Assert.Equal("@I1@", structured.GetProperty("person").GetProperty("xref").GetString());
    }

    [Fact]
    public async Task ToolsCall_WithLegacyFlatHint_ReturnsIsError()
    {
        string path = WriteGed();
        await using var client = McpStdioTestClient.Start(path);
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "find_person",
            arguments = new { query = "Frederick Morrill", hints = new { birthYear = 1841 } },
        }, ShortTimeout);

        Assert.True(response.GetProperty("result").GetProperty("isError").GetBoolean());
    }

    [Theory]
    [InlineData("{\"birth\":\"1741\"}", "hints.birth must be an object")]
    [InlineData("{\"birth\":{\"year\":\"1741\"}}", "hints.birth.year must be an integer")]
    public async Task ToolsCall_MisshapenHint_NamesTheFieldOverRealJsonRpc(string hintsJson, string expected)
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        using var arguments = JsonDocument.Parse($$"""{"query":"Frederick Morrill","hints":{{hintsJson}}}""");
        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "find_person",
            arguments = arguments.RootElement,
        }, ShortTimeout);

        var result = response.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Contains(expected, result.GetProperty("content")[0].GetProperty("text").GetString());
    }

    // -------------------------------------------------------------------
    // maxResults, over real stdio JSON-RPC: proves the wire-level integer
    // binds through the SDK's argument binder, not just
    // FindPersonTool.HandleAsync called in-process.
    // -------------------------------------------------------------------

    string WriteTenJaneDoesGed()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("0 HEAD");
        sb.AppendLine("1 GEDC");
        sb.AppendLine("2 VERS 7.0");
        for (int i = 1; i <= 10; i++)
        {
            sb.AppendLine($"0 @I{i:D2}@ INDI");
            sb.AppendLine("1 NAME Jane /Doe/");
            sb.AppendLine("1 SEX F");
        }
        sb.AppendLine("0 TRLR");
        string path = Path.Combine(_dir, "ten.ged");
        File.WriteAllText(path, sb.ToString());
        return path;
    }

    [Fact]
    public async Task ToolsCall_MaxResults_Integer_CapsCandidatesOverRealJsonRpc()
    {
        await using var client = McpStdioTestClient.Start(WriteTenJaneDoesGed());
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "find_person",
            arguments = new { query = "Jane Doe", maxResults = 3 },
        }, ShortTimeout);

        var structured = response.GetProperty("result").GetProperty("structuredContent");
        Assert.Equal("candidates", structured.GetProperty("matchType").GetString());
        Assert.Equal(3, structured.GetProperty("candidates").GetArrayLength());
        Assert.Equal(10, structured.GetProperty("totalMatches").GetInt32());
        Assert.True(structured.GetProperty("truncated").GetBoolean());
    }

    [Fact]
    public async Task ToolsCall_MaxResultsTwenty_IsAcceptedOverRealJsonRpc()
    {
        await using var client = McpStdioTestClient.Start(WriteTenJaneDoesGed());
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "find_person",
            arguments = new { query = "Jane Doe", maxResults = 20 },
        }, ShortTimeout);

        var structured = response.GetProperty("result").GetProperty("structuredContent");
        Assert.Equal(10, structured.GetProperty("candidates").GetArrayLength());
        Assert.Equal(10, structured.GetProperty("totalMatches").GetInt32());
        Assert.False(structured.GetProperty("truncated").GetBoolean());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("21")]
    [InlineData("\"all\"")]
    public async Task ToolsCall_MaxResultsInvalid_ReturnsIsErrorOverRealJsonRpc(string maxResultsJson)
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        using var arguments = JsonDocument.Parse($$"""{"query":"Frederick Morrill","maxResults":{{maxResultsJson}}}""");
        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "find_person",
            arguments = arguments.RootElement,
        }, ShortTimeout);

        var result = response.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean());
    }

    [Fact]
    public async Task ToolsCall_GetDocumentStats_ReturnsCountsAndVersionForNoArguments()
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "get_document_stats",
            arguments = new { },
        }, ShortTimeout);

        var result = response.GetProperty("result");
        Assert.False(result.TryGetProperty("isError", out var isErr) && isErr.GetBoolean());

        var structured = result.GetProperty("structuredContent");
        Assert.Equal(1, structured.GetProperty("personCount").GetInt32());
        Assert.Equal(0, structured.GetProperty("familyCount").GetInt32());
        Assert.Equal("7.0", structured.GetProperty("gedVersion").GetString());
    }

    [Fact]
    public async Task ToolsCall_GetRecord_ResolvesAPersonXref()
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "get_record",
            arguments = new { xref = "@I1@" },
        }, ShortTimeout);

        var result = response.GetProperty("result");
        Assert.False(result.TryGetProperty("isError", out var isErr) && isErr.GetBoolean());

        var structured = result.GetProperty("structuredContent");
        Assert.Equal("person", structured.GetProperty("recordType").GetString());
        Assert.Equal("@I1@", structured.GetProperty("xref").GetString());
        Assert.Equal("Frederick Morrill", structured.GetProperty("name").GetString());
        Assert.Equal("12 MAR 1841", structured.GetProperty("birth").GetProperty("date").GetString());
    }

    [Theory]
    [InlineData("\"yes\"", "includeSources must be true or false, not a string")]
    [InlineData("1", "includeSources must be true or false, not a number")]
    public async Task ToolsCall_GetRecord_MisTypedIncludeSources_NamesTheFieldOverRealJsonRpc(string value, string expected)
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        using var arguments = JsonDocument.Parse($$"""{"xref":"@I1@","includeSources":{{value}}}""");
        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "get_record",
            arguments = arguments.RootElement,
        }, ShortTimeout);

        var result = response.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Contains(expected, result.GetProperty("content")[0].GetProperty("text").GetString());
    }

    string WriteFamilyGed()
    {
        string path = Path.Combine(_dir, "family.ged");
        File.WriteAllText(path, """
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Cornelius /Ashworth/
            1 SEX M
            1 BIRT
            2 DATE 1741
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Beatrice /Fenwick/
            1 SEX F
            1 BIRT
            2 DATE 1745
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Levi /Ashworth/
            1 SEX M
            1 BIRT
            2 DATE 1770
            1 FAMC @F1@
            0 @I4@ INDI
            1 NAME Nobody /Known/
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I3@
            0 TRLR

            """);
        return path;
    }

    async Task<JsonElement> CallTool(McpStdioTestClient client, string name, string argumentsJson)
    {
        using var arguments = JsonDocument.Parse(argumentsJson);
        var response = await client.SendRequestAsync("tools/call", new { name, arguments = arguments.RootElement }, ShortTimeout);
        var result = response.GetProperty("result");
        Assert.False(result.TryGetProperty("isError", out var isError) && isError.GetBoolean(), result.ToString());
        return result.GetProperty("structuredContent");
    }

    [Fact]
    public async Task ToolsCall_GetRecords_ReturnsRecordsInOrderWithNotFoundSlots_OverRealJsonRpc()
    {
        await using var client = McpStdioTestClient.Start(WriteFamilyGed());
        await client.InitializeAsync(ShortTimeout);

        var result = await CallTool(client, "get_records", """{"xrefs":["@F1@","@I99@","@I1@"],"includeSources":true}""");

        var records = result.GetProperty("records");
        Assert.Equal(["family", "not_found", "person"],
            records.EnumerateArray().Select(r => r.GetProperty("recordType").GetString()!));
        Assert.Equal(0, result.GetProperty("sources").GetArrayLength());
    }

    [Fact]
    public async Task ToolsCall_SelectTargets_DrawsFromTheBoundDocument_OverRealJsonRpc()
    {
        await using var client = McpStdioTestClient.Start(WriteFamilyGed());
        await client.InitializeAsync(ShortTimeout);

        var result = await CallTool(client, "select_targets", """{"people":2,"surnames":["Ashworth"]}""");

        Assert.False(result.TryGetProperty("source", out _));
        Assert.True(result.GetProperty("totalCandidates").GetInt32() > 0);
        var people = result.GetProperty("targets").EnumerateArray().Select(t => t.GetProperty("xref").GetString()).Distinct();
        Assert.InRange(people.Count(), 1, 2);
    }

    [Fact]
    public async Task ToolsCall_GetRecord_UnresolvableXref_ReturnsNotFound()
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "get_record",
            arguments = new { xref = "@I99999@" },
        }, ShortTimeout);

        var structured = response.GetProperty("result").GetProperty("structuredContent");
        Assert.Equal("not_found", structured.GetProperty("recordType").GetString());
    }

    [Fact]
    public async Task ToolsCall_GetRecord_DefaultMediaDir_ResolvesASelfDescribingPathUnderTheGedcomDir()
    {
        // No --media-dir given: the default is the GEDCOM's own directory,
        // matching generate. A self-describing "media/..." payload -- the
        // shape MediaFileRequest.NormalizePath always produces -- resolves
        // correctly against that plain default with no special-casing.
        string mediaSubdir = Path.Combine(_dir, "media");
        Directory.CreateDirectory(mediaSubdir);
        File.WriteAllText(Path.Combine(mediaSubdir, "portrait.jpg"), "fake-jpeg-bytes");

        string path = Path.Combine(_dir, "test.ged");
        File.WriteAllText(path, """
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @M1@ OBJE
            1 FILE media/portrait.jpg
            2 FORM image/jpeg
            0 @I1@ INDI
            1 NAME Frederick /Morrill/
            1 SEX M
            1 OBJE @M1@
            0 TRLR

            """);

        await using var client = McpStdioTestClient.Start(path);
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "get_record",
            arguments = new { xref = "@I1@" },
        }, ShortTimeout);

        var file = response.GetProperty("result").GetProperty("structuredContent")
            .GetProperty("media")[0].GetProperty("files")[0];
        Assert.True(file.GetProperty("resolved").GetBoolean());
        Assert.Equal(Path.Combine(mediaSubdir, "portrait.jpg"), file.GetProperty("path").GetString());
    }

    // -------------------------------------------------------------------
    // Transport discipline and lifecycle
    // -------------------------------------------------------------------

    [Fact]
    public async Task EveryStdoutLine_IsValidJsonRpc_NeverContaminatedByDiagnostics()
    {
        await using var client = McpStdioTestClient.Start(WriteGed());

        var initResponse = await client.SendRequestAsync("initialize", new
        {
            protocolVersion = "2025-06-18",
            capabilities = new { },
            clientInfo = new { name = "test", version = "0.0.1" },
        }, ShortTimeout);
        await client.SendNotificationAsync("notifications/initialized");
        var listResponse = await client.SendRequestAsync("tools/list", null, ShortTimeout);
        var callResponse = await client.SendRequestAsync("tools/call", new
        {
            name = "find_person",
            arguments = new { query = "Frederick Morrill" },
        }, ShortTimeout);

        foreach (var response in new[] { initResponse, listResponse, callResponse })
        {
            Assert.Equal("2.0", response.GetProperty("jsonrpc").GetString());
            Assert.True(response.TryGetProperty("result", out _));
        }
    }

    [Fact]
    public async Task ClosingStdin_ExitsPromptlyWithCodeZero()
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);
        await client.SendRequestAsync("tools/list", null, ShortTimeout);

        int exitCode = await client.CloseStdinAndWaitForExitAsync(ShortTimeout);

        Assert.Equal(0, exitCode);
    }

    // -------------------------------------------------------------------
    // Resident document reload
    // -------------------------------------------------------------------

    [Fact]
    public async Task DocumentChangedOnDisk_ReloadsAndReflectsTheChangeOnTheNextCall()
    {
        string path = WriteGed("Frederick /Morrill/");
        await using var client = McpStdioTestClient.Start(path);
        await client.InitializeAsync(ShortTimeout);

        var before = await client.SendRequestAsync("tools/call", new
        {
            name = "find_person",
            arguments = new { query = "Gwendolyn Ashworth" },
        }, ShortTimeout);
        Assert.Equal("none", before.GetProperty("result").GetProperty("structuredContent").GetProperty("matchType").GetString());

        // Replace the file with a version containing the person we just
        // failed to find, with a distinguishable mtime.
        File.WriteAllText(path, """
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Gwendolyn /Ashworth/
            1 SEX F
            0 TRLR

            """);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(5));

        var after = await client.SendRequestAsync("tools/call", new
        {
            name = "find_person",
            arguments = new { query = "Gwendolyn Ashworth" },
        }, ShortTimeout);

        var structured = after.GetProperty("result").GetProperty("structuredContent");
        Assert.Equal("single", structured.GetProperty("matchType").GetString());
        Assert.Equal("@I1@", structured.GetProperty("person").GetProperty("xref").GetString());
    }

    // -------------------------------------------------------------------
    // validate_changeset / apply_changeset
    // -------------------------------------------------------------------

    string WriteChangeset(string json)
    {
        string path = Path.Combine(_dir, "changeset.json");
        File.WriteAllText(path, json);
        return path;
    }

    const string AddNoteToI1Changeset = """
        { "items": [ { "item": 1, "ops": [
          { "op": "createOrUpdateNote", "record": "@I1@", "text": "A note." } ] } ] }
        """;

    [Fact]
    public async Task ToolsCall_DescribeChangesetOps_ReturnsTheDialectCatalog()
    {
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "describe_changeset_ops",
            arguments = new { },
        }, ShortTimeout);

        var structured = response.GetProperty("result").GetProperty("structuredContent");
        Assert.True(structured.GetProperty("envelope").TryGetProperty("example", out _));
        var ops = structured.GetProperty("ops");
        Assert.True(ops.GetArrayLength() >= 17);
        Assert.Contains(
            ops.EnumerateArray().Select(o => o.GetProperty("op").GetString()),
            name => name == "createOrUpdateVital");
    }

    [Fact]
    public async Task ToolsCall_ValidateChangeset_SucceedsAndLeavesTheFileUntouched()
    {
        string gedPath = WriteGed();
        byte[] before = File.ReadAllBytes(gedPath);
        string changesetPath = WriteChangeset(AddNoteToI1Changeset);
        await using var client = McpStdioTestClient.Start(gedPath);
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "validate_changeset",
            arguments = new { changesetPath, items = "all" },
        }, ShortTimeout);

        var structured = response.GetProperty("result").GetProperty("structuredContent");
        Assert.True(structured.GetProperty("success").GetBoolean());
        Assert.Equal(before, File.ReadAllBytes(gedPath));
    }

    string WritePolicy(string json)
    {
        string path = Path.Combine(_dir, "policy.json");
        File.WriteAllText(path, json);
        return path;
    }

    [Fact]
    public async Task PolicyFile_ThatIsMalformed_Exits1WithEmptyStdout()
    {
        string policy = WritePolicy("""{ "bannedPhrase": [] }""");

        var (exitCode, stdout, stderr) = await McpStdioTestClient.RunToCompletionAsync(
            ShortTimeout, "mcp", "--input", WriteGed(), "--policy", policy);

        Assert.Equal(1, exitCode);
        Assert.Equal("", stdout);
        Assert.Contains("unknown key \"bannedPhrase\"", stderr);
    }

    [Fact]
    public async Task ToolsCall_ValidateChangeset_UnderAPolicy_ReportsTheViolation()
    {
        string gedPath = WriteGed();
        string changesetPath = WriteChangeset(AddNoteToI1Changeset);
        string policy = WritePolicy("""{ "bannedPhrases": ["a note"] }""");
        await using var client = McpStdioTestClient.Start(gedPath, "--policy", policy);
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "validate_changeset",
            arguments = new { changesetPath, items = "all" },
        }, ShortTimeout);

        var structured = response.GetProperty("result").GetProperty("structuredContent");
        Assert.False(structured.GetProperty("success").GetBoolean());
        Assert.Contains("banned phrase", structured.GetProperty("errors")[0].GetString());
    }

    [Fact]
    public async Task ToolsCall_ValidateChangeset_WithCards_ReturnsAPointsPreview()
    {
        string changesetPath = WriteChangeset(AddNoteToI1Changeset);
        await using var client = McpStdioTestClient.Start(WriteGed());
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "validate_changeset",
            arguments = new
            {
                changesetPath, items = "all",
                cards = new[] { new { xref = "@I1@", @class = "enrich-person", gap = "enrich-death", points = 7 } },
            },
        }, ShortTimeout);

        var preview = response.GetProperty("result").GetProperty("structuredContent").GetProperty("pointsPreview");
        Assert.Equal(0, preview.GetProperty("total").GetInt32());
        Assert.Single(preview.GetProperty("notClosed").EnumerateArray());
    }

    [Fact]
    public async Task ToolsCall_ApplyChangeset_WritesTheBoundFile()
    {
        string gedPath = WriteGed();
        string changesetPath = WriteChangeset(AddNoteToI1Changeset);
        await using var client = McpStdioTestClient.Start(gedPath);
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "apply_changeset",
            arguments = new { changesetPath, items = "all" },
        }, ShortTimeout);

        var structured = response.GetProperty("result").GetProperty("structuredContent");
        Assert.True(structured.GetProperty("success").GetBoolean());
        Assert.Contains("A note.", File.ReadAllText(gedPath));
    }

    [Fact]
    public async Task ToolsCall_ApplyChangeset_OnReadOnlyServer_RefusesAndLeavesTheFileUntouched()
    {
        string gedPath = WriteGed();
        byte[] before = File.ReadAllBytes(gedPath);
        string changesetPath = WriteChangeset(AddNoteToI1Changeset);
        await using var client = McpStdioTestClient.Start(gedPath, "--read-only");
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "apply_changeset",
            arguments = new { changesetPath, items = "all" },
        }, ShortTimeout);

        var result = response.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Contains("--read-only", result.GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Equal(before, File.ReadAllBytes(gedPath));
    }

    [Fact]
    public async Task ToolsCall_ValidateChangeset_WithReportPath_ReturnsADigestAndWritesTheFullResult()
    {
        string gedPath = WriteGed();
        string changesetPath = WriteChangeset(AddNoteToI1Changeset);
        string reportPath = Path.Combine(_dir, "validate-report.json");
        await using var client = McpStdioTestClient.Start(gedPath);
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "validate_changeset",
            arguments = new { changesetPath, items = "all", reportPath },
        }, ShortTimeout);

        var structured = response.GetProperty("result").GetProperty("structuredContent");
        Assert.True(structured.GetProperty("success").GetBoolean());
        Assert.Equal(reportPath, structured.GetProperty("reportWrittenTo").GetString());
        Assert.False(structured.TryGetProperty("log", out _));
        var report = JsonNode.Parse(File.ReadAllText(reportPath))!;
        Assert.True(report["success"]!.GetValue<bool>());
        Assert.Equal(report["log"]!.AsArray().Count, structured.GetProperty("logCount").GetInt32());
        Assert.Equal(reportPath, report["reportWrittenTo"]!.GetValue<string>());
    }

    [Fact]
    public async Task ToolsCall_ApplyChangeset_WithReportPath_WritesTheReportAndTheBoundFile()
    {
        string gedPath = WriteGed();
        string changesetPath = WriteChangeset(AddNoteToI1Changeset);
        string reportPath = Path.Combine(_dir, "apply-report.json");
        await using var client = McpStdioTestClient.Start(gedPath);
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "apply_changeset",
            arguments = new { changesetPath, items = "all", reportPath },
        }, ShortTimeout);

        var structured = response.GetProperty("result").GetProperty("structuredContent");
        Assert.True(structured.GetProperty("success").GetBoolean());
        Assert.Contains("A note.", File.ReadAllText(gedPath));
        Assert.Equal(reportPath, structured.GetProperty("reportWrittenTo").GetString());
        Assert.Equal(0, structured.GetProperty("errorCount").GetInt32());
        var report = JsonNode.Parse(File.ReadAllText(reportPath))!;
        Assert.True(report["success"]!.GetValue<bool>());
        Assert.NotNull(report["log"]);
    }

    [Fact]
    public async Task ToolsCall_ApplyChangeset_WithAnExistingReport_RefusesAndLeavesTheFileUntouched()
    {
        string gedPath = WriteGed();
        byte[] before = File.ReadAllBytes(gedPath);
        string changesetPath = WriteChangeset(AddNoteToI1Changeset);
        string reportPath = Path.Combine(_dir, "stale-report.json");
        File.WriteAllText(reportPath, "stale");
        await using var client = McpStdioTestClient.Start(gedPath);
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "apply_changeset",
            arguments = new { changesetPath, items = "all", reportPath },
        }, ShortTimeout);

        var result = response.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Contains("already exists", result.GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Equal(before, File.ReadAllBytes(gedPath));
        Assert.Equal("stale", File.ReadAllText(reportPath));
    }

    [Fact]
    public async Task ToolsCall_DraftChangeset_WithReportPath_ReturnsADigestAndWritesTheFullResult()
    {
        string gedPath = WriteGed();
        string reportPath = Path.Combine(_dir, "draft-report.json");
        var findings = new[]
        {
            new
            {
                id = "F-1", extract = "DEATH 26 Mar 2013",
                source = new { name = "Find a Grave", locator = "Memorial #1", @class = "derivative", information = "primary" },
                target = new { xref = "@I1@" },
                facts = new[] { new { record = "@I1@", fact = "DEAT", date = "26 Mar 2013", place = "Rugby", quay = 2 } },
            },
        };
        await using var client = McpStdioTestClient.Start(gedPath);
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "draft_changeset",
            arguments = new { findings, reportPath },
        }, ShortTimeout);

        var structured = response.GetProperty("result").GetProperty("structuredContent");
        Assert.True(structured.GetProperty("success").GetBoolean(), structured.GetRawText());
        Assert.Equal(reportPath, structured.GetProperty("reportWrittenTo").GetString());
        Assert.False(structured.TryGetProperty("changeset", out _));
        var item = Assert.Single(structured.GetProperty("items").EnumerateArray());
        var report = JsonNode.Parse(File.ReadAllText(reportPath))!;
        Assert.NotNull(report["changeset"]);
        Assert.Equal(
            Assert.Single(report["changeset"]!["items"]!.AsArray())!["ops"]!.AsArray().Count,
            item.GetProperty("ops").GetInt32());
    }

    [Fact]
    public async Task ToolsCall_ValidateChangeset_OnReadOnlyServer_StillWorks()
    {
        // --read-only disables the write path only; the dry-run preview
        // tool stays available so an agent can still check a changeset.
        string gedPath = WriteGed();
        string changesetPath = WriteChangeset(AddNoteToI1Changeset);
        await using var client = McpStdioTestClient.Start(gedPath, "--read-only");
        await client.InitializeAsync(ShortTimeout);

        var response = await client.SendRequestAsync("tools/call", new
        {
            name = "validate_changeset",
            arguments = new { changesetPath, items = "all" },
        }, ShortTimeout);

        var structured = response.GetProperty("result").GetProperty("structuredContent");
        Assert.True(structured.GetProperty("success").GetBoolean());
    }
}
