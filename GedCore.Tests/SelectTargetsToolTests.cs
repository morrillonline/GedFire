using System.Text.Json;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

public class SelectTargetsToolTests : IDisposable
{
    readonly TempDocumentSessions _sessions = new();

    public void Dispose() => _sessions.Dispose();

    const string Ged = """
        0 HEAD
        1 GEDC
        2 VERS 5.5.1
        0 @I1@ INDI
        1 NAME William /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE 1852
        2 PLAC Missouri
        0 @I2@ INDI
        1 NAME Harriet /Ashworth/
        1 SEX F
        1 BIRT
        2 DATE 1855
        2 PLAC Missouri
        0 @I3@ INDI
        1 NAME Someone /Else/
        1 SEX M
        1 BIRT
        2 DATE 1850
        """;

    SelectTargetsTool Tool() => new(_sessions.Open(Ged), new ToolGate());

    static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    static async Task<CallToolResult> Call(SelectTargetsTool tool, string count, string surnames) =>
        await tool.HandleAsync(Json(count), Json(surnames), default, CancellationToken.None);

    static async Task<CallToolResult> CallXrefs(SelectTargetsTool tool, string xrefs) =>
        await tool.HandleAsync(default, default, Json(xrefs), CancellationToken.None);

    static string ErrorText(CallToolResult result) => ((TextContentBlock)result.Content[0]).Text;

    [Theory]
    [InlineData(false, "ABT 1872", "", 1, 2)]
    [InlineData(true, "ABT 1872", "", 1, 2)]
    [InlineData(false, "ABT 1872", "Penobscot, Maine", 3, 0)]
    [InlineData(true, "ABT 1872", "Penobscot, Maine", 3, 0)]
    [InlineData(false, "4 JUL 1872", "", 3, 0)]
    [InlineData(true, "4 JUL 1872", "", 3, 0)]
    [InlineData(false, "", "", 1, 2)]
    [InlineData(true, "", "", 1, 2)]
    public async Task BareBonesGate_ReportsSuppressedCards(bool explicitPeople, string date, string place, int count, int suppressedCount)
    {
        string ged = $"""
            0 HEAD
            1 GEDC
            2 VERS 5.5.1
            0 @I1@ INDI
            1 NAME Ada /Ashworth/
            1 BIRT
            2 DATE {date}
            2 PLAC {place}
            """;
        var tool = new SelectTargetsTool(_sessions.Open(ged), new ToolGate());

        var result = explicitPeople ? await CallXrefs(tool, "[\"@I1@\"]") : await Call(tool, "50", "[\"Ashworth\"]");

        Assert.NotEqual(true, result.IsError);
        var root = result.StructuredContent!.Value;
        Assert.Equal(count, root.GetProperty("count").GetInt32());
        Assert.Equal(count, root.GetProperty("totalCandidates").GetInt32());
        var suppressed = root.GetProperty("suppressedCards").EnumerateArray().ToList();
        Assert.Equal(suppressedCount, suppressed.Count);
        Assert.All(suppressed, card =>
        {
            Assert.Equal("@I1@", card.GetProperty("xref").GetString());
            Assert.Equal("Ada Ashworth", card.GetProperty("name").GetString());
            Assert.Contains(card.GetProperty("cardType").GetString(), new[] { "New parent", "New spouse" });
            Assert.Equal("bare-bones subject \u2014 enrich first", card.GetProperty("reason").GetString());
        });
    }

    [Fact]
    public async Task SelectTargets_ReturnsTheWantedDocumentWithoutTheGedcomPath()
    {
        var result = await Call(Tool(), "5", "[\"Ashworth\"]");

        Assert.NotEqual(true, result.IsError);
        var root = result.StructuredContent!.Value;
        Assert.False(root.TryGetProperty("source", out _));
        Assert.Equal(["Ashworth"], root.GetProperty("surnames").EnumerateArray().Select(s => s.GetString()!));
        Assert.True(root.GetProperty("totalCandidates").GetInt32() >= 2);
        Assert.Equal(root.GetProperty("count").GetInt32(), root.GetProperty("targets").GetArrayLength());
        Assert.True(root.GetProperty("draw").TryGetProperty("seed", out _));
        Assert.Empty(root.GetProperty("suppressedCards").EnumerateArray());
    }

    [Theory]
    [InlineData(false, "", "", false)]
    [InlineData(true, "", "", false)]
    [InlineData(false, "5 NOV 1874", "", true)]
    [InlineData(true, "5 NOV 1874", "", true)]
    [InlineData(false, "", "Maine", true)]
    [InlineData(true, "", "Maine", true)]
    public async Task BareBonesFamily_ReportsSuppressionUnlessMarriageAnchored(bool explicitPeople, string date, string place, bool childExpected)
    {
        string ged = $"""
            0 HEAD
            1 GEDC
            2 VERS 5.5.1
            0 @I1@ INDI
            1 NAME Adam /Ashworth/
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Ada /Ashworth/
            1 FAMS @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 MARR
            2 DATE {date}
            2 PLAC {place}
            """;
        var tool = new SelectTargetsTool(_sessions.Open(ged), new ToolGate());

        var result = explicitPeople
            ? await CallXrefs(tool, "[\"@I1@\", \"@I2@\"]")
            : await Call(tool, "50", "[\"Ashworth\"]");

        Assert.NotEqual(true, result.IsError);
        var root = result.StructuredContent!.Value;
        Assert.Equal(childExpected ? 1 : 0, root.GetProperty("targets").EnumerateArray()
            .Count(card => card.GetProperty("cardType").GetString() == "New child"));
        var suppressedChildren = root.GetProperty("suppressedCards").EnumerateArray()
            .Where(card => card.GetProperty("cardType").GetString() == "New child").ToList();
        Assert.Equal(childExpected ? 0 : 1, suppressedChildren.Count);
        if (!childExpected)
        {
            var card = Assert.Single(suppressedChildren);
            Assert.Equal("@I1@", card.GetProperty("xref").GetString());
            Assert.Equal("Adam Ashworth", card.GetProperty("name").GetString());
            Assert.Equal("bare-bones family (both spouses and marriage lack anchors) \u2014 enrich first", card.GetProperty("reason").GetString());
        }
    }

    [Fact]
    public async Task SelectTargets_EveryTargetCarriesPossibleDuplicateOfAndNoBirthPlace()
    {
        var result = await Call(Tool(), "50", "[\"Ashworth\"]");

        foreach (var target in result.StructuredContent!.Value.GetProperty("targets").EnumerateArray())
        {
            Assert.Equal(JsonValueKind.Array, target.GetProperty("possibleDuplicateOf").ValueKind);
            Assert.False(target.TryGetProperty("birthPlace", out _));
        }
    }

    [Fact]
    public async Task SelectTargets_TargetWithTwin_IsStillDrawnAndNamesTheTwin()
    {
        const string twinGed = Ged + """

            0 @I4@ INDI
            1 NAME William /Ashworth/
            1 SEX M
            1 BIRT
            2 DATE 1852
            2 PLAC Missouri
            """;
        var tool = new SelectTargetsTool(_sessions.Open(twinGed), new ToolGate());

        var result = await Call(tool, "50", "[\"Ashworth\"]");

        var targets = result.StructuredContent!.Value.GetProperty("targets").EnumerateArray().ToList();
        var twinned = targets.Where(t => t.GetProperty("xref").GetString() == "@I1@").ToList();
        Assert.NotEmpty(twinned);
        foreach (var target in twinned)
        {
            var duplicate = Assert.Single(target.GetProperty("possibleDuplicateOf").EnumerateArray());
            Assert.Equal("@I4@", duplicate.GetProperty("xref").GetString());
            Assert.True(duplicate.GetProperty("score").GetDouble() >= 70);
        }
        var others = targets.Where(t => t.GetProperty("xref").GetString() == "@I2@").ToList();
        Assert.NotEmpty(others);
        Assert.All(others, t => Assert.Equal(0, t.GetProperty("possibleDuplicateOf").GetArrayLength()));
    }

    [Fact]
    public async Task SelectTargets_OnlyDrawsPeopleWhoMatchTheSurnames()
    {
        var result = await Call(Tool(), "50", "[\"Ashworth\"]");

        var xrefs = result.StructuredContent!.Value.GetProperty("targets").EnumerateArray()
            .Select(t => t.GetProperty("xref").GetString()!).ToHashSet();
        Assert.DoesNotContain("@I3@", xrefs);
        Assert.NotEmpty(xrefs);
    }

    [Fact]
    public async Task SelectTargets_CountOfOne_ReturnsEveryCardOfOnePerson()
    {
        var result = await Call(Tool(), "1", "[\"Ashworth\"]");

        var targets = result.StructuredContent!.Value.GetProperty("targets").EnumerateArray().ToList();
        Assert.Single(targets.Select(t => t.GetProperty("xref").GetString()).Distinct());
        Assert.Equal(targets.Count, result.StructuredContent!.Value.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task SelectTargets_MatchesTheCommandsDrawForTheSameSeed()
    {
        var session = _sessions.Open(Ged);
        var snapshot = await session.GetSnapshotAsync(CancellationToken.None);
        var candidates = GedFire.TargetSelection.GapDetector.Detect(snapshot.Model, ["Ashworth"]);

        var result = await Call(new SelectTargetsTool(session, new ToolGate()), "50", "[\"Ashworth\"]");

        var root = result.StructuredContent!.Value;
        long seed = root.GetProperty("draw").GetProperty("seed").GetInt64();
        var expected = GedFire.TargetSelection.TargetDrawer.DrawPack(snapshot.Model, candidates, 50, seed).Targets
            .Select(t => (t.Xref, t.CardType));
        Assert.Equal(expected, root.GetProperty("targets").EnumerateArray()
            .Select(t => (t.GetProperty("xref").GetString()!, t.GetProperty("cardType").GetString()!)));
    }

    [Theory]
    [InlineData("null", "[\"Ashworth\"]", "people is required")]
    [InlineData("\"5\"", "[\"Ashworth\"]", "people must be an integer between 1 and")]
    [InlineData("0", "[\"Ashworth\"]", "people must be an integer between 1 and")]
    [InlineData("5", "null", "surnames is required")]
    [InlineData("5", "[]", "surnames is required")]
    [InlineData("5", "\"Ashworth\"", "surnames must be an array")]
    [InlineData("5", "[\"Ashworth\", 2]", "surnames[1] must be a non-blank string")]
    public async Task SelectTargets_BadArguments_AreRejectedByFieldName(string count, string surnames, string expected)
    {
        var result = await Call(Tool(), count, surnames);

        Assert.True(result.IsError);
        Assert.Contains(expected, ErrorText(result));
    }

    [Fact]
    public void Tool_IsReadOnlyButNotIdempotentBecauseEachDrawIsClockSeeded()
    {
        var tool = Tool().ToMcpServerTool();

        Assert.Equal("select_targets", tool.ProtocolTool.Name);
        Assert.True(tool.ProtocolTool.Annotations!.ReadOnlyHint);
        Assert.False(tool.ProtocolTool.Annotations.IdempotentHint);
    }

    // -------------------------------------------------------------------
    // Explicit xrefs: no draw, deterministic scoring of exactly the given people
    // -------------------------------------------------------------------

    const string XrefGed = """
        0 HEAD
        1 GEDC
        2 VERS 5.5.1
        0 @I10@ INDI
        1 NAME Robert /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE 15 MAR 1820
        2 PLAC Boston, Massachusetts
        2 SOUR @S1@
        1 DEAT
        2 DATE 2 FEB 1890
        2 PLAC Boston, Massachusetts
        2 SOUR @S1@
        1 FAMC @F1@
        1 FAMS @F2@
        0 @I11@ INDI
        1 NAME Henry /Ashworth/
        1 SEX M
        1 FAMS @F1@
        0 @I12@ INDI
        1 NAME Sarah /Price/
        1 SEX F
        1 FAMS @F1@
        0 @I13@ INDI
        1 NAME Jane /Smith/
        1 SEX F
        1 FAMS @F2@
        0 @I14@ INDI
        1 NAME Thomas /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE 1850
        2 PLAC Maine
        1 FAMC @F2@
        0 @F1@ FAM
        1 HUSB @I11@
        1 WIFE @I12@
        1 CHIL @I10@
        0 @F2@ FAM
        1 HUSB @I10@
        1 WIFE @I13@
        1 CHIL @I14@
        1 MARR
        2 DATE 20 JUN 1845
        2 PLAC Boston, Massachusetts
        2 SOUR @S1@
        """;

    SelectTargetsTool XrefTool() => new(_sessions.Open(XrefGed), new ToolGate());

    [Fact]
    public async Task Xrefs_CalledTwiceWithTheSameList_ReturnsIdenticalResults()
    {
        var tool = XrefTool();

        var first = await CallXrefs(tool, "[\"@I14@\", \"@I13@\"]");
        var second = await CallXrefs(tool, "[\"@I14@\", \"@I13@\"]");

        Assert.NotEqual(true, first.IsError);
        Assert.Equal(first.StructuredContent!.Value.GetRawText(), second.StructuredContent!.Value.GetRawText());
    }

    [Fact]
    public async Task Xrefs_EnvelopeKeepsGeneratedCountAndTargets_AndSeedIsNull()
    {
        var result = await CallXrefs(XrefTool(), "[\"@I14@\"]");

        Assert.NotEqual(true, result.IsError);
        var root = result.StructuredContent!.Value;
        Assert.True(root.TryGetProperty("generated", out _));
        Assert.Equal(root.GetProperty("count").GetInt32(), root.GetProperty("targets").GetArrayLength());
        Assert.Equal(0, root.GetProperty("surnames").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("draw").GetProperty("seed").ValueKind);
    }

    [Fact]
    public async Task Xrefs_ManWithEveryFactExactAndFullFamily_GetsOnlyHisBiographyCard()
    {
        var result = await CallXrefs(XrefTool(), "[\"@I10@\"]");

        var root = result.StructuredContent!.Value;
        var target = Assert.Single(root.GetProperty("targets").EnumerateArray());
        Assert.Equal("@I10@", target.GetProperty("xref").GetString());
        Assert.Equal("Biography", target.GetProperty("cardType").GetString());
        Assert.Equal(3, target.GetProperty("nominalPoints").GetInt32());
        Assert.Equal(1, root.GetProperty("count").GetInt32());
        Assert.Equal(0, root.GetProperty("totalCandidates").GetInt32());
        Assert.Equal(0, root.GetProperty("xrefsWithoutGaps").GetArrayLength());
    }

    [Fact]
    public async Task Xrefs_ManWithOtherGaps_GetsTheSameCardsAsBefore_ThenOneBiography()
    {
        var result = await CallXrefs(XrefTool(), "[\"@I14@\"]");

        var cardTypes = result.StructuredContent!.Value.GetProperty("targets").EnumerateArray()
            .Select(t => t.GetProperty("cardType").GetString()!).ToList();
        Assert.Equal(["New spouse", "Enrich person", "Biography"], cardTypes);
    }

    [Fact]
    public async Task Xrefs_AManBornWithinTheLastHundredYears_IsScoredLikeAnyoneNamed()
    {
        const string ged = """
            0 HEAD
            1 GEDC
            2 VERS 5.5.1
            0 @I1@ INDI
            1 NAME Ada /Ashworth/
            1 SEX M
            1 BIRT
            2 DATE 15 MAR 1990
            0 TRLR
            """;

        var result = await CallXrefs(new SelectTargetsTool(_sessions.Open(ged), new ToolGate()), "[\"@I1@\"]");

        var root = result.StructuredContent!.Value;
        var cardTypes = root.GetProperty("targets").EnumerateArray().Select(t => t.GetProperty("cardType").GetString()!).ToList();
        Assert.Contains("Enrich person", cardTypes);
        Assert.Contains("Biography", cardTypes);
        Assert.Equal(0, root.GetProperty("xrefsWithoutGaps").GetArrayLength());
    }

    [Theory]
    [InlineData("F", "15 MAR 1820", "2 FEB 1890")]   // a woman with no gap
    public async Task Xrefs_PersonWhoGetsNoCardAtAll_IsNamedInXrefsWithoutGaps(string sex, string born, string died)
    {
        string ged = $"""
            0 HEAD
            1 GEDC
            2 VERS 5.5.1
            0 @I1@ INDI
            1 NAME Ada /Ashworth/
            1 SEX {sex}
            1 BIRT
            2 DATE {born}
            2 PLAC Boston, Massachusetts
            2 SOUR @S1@
            1 DEAT
            2 DATE {died}
            2 PLAC Boston, Massachusetts
            2 SOUR @S1@
            1 FAMC @F1@
            1 FAMS @F2@
            0 @I2@ INDI
            1 NAME Henry /Ashworth/
            1 SEX M
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Sarah /Price/
            1 SEX F
            1 FAMS @F1@
            0 @I4@ INDI
            1 NAME Tom /Smith/
            1 SEX M
            1 FAMS @F2@
            0 @I5@ INDI
            1 NAME Child /Smith/
            1 FAMC @F2@
            0 @F1@ FAM
            1 HUSB @I2@
            1 WIFE @I3@
            1 CHIL @I1@
            0 @F2@ FAM
            1 HUSB @I4@
            1 WIFE @I1@
            1 CHIL @I5@
            1 MARR
            2 DATE 20 JUN 1845
            2 PLAC Boston, Massachusetts
            2 SOUR @S1@
            0 @S1@ SOUR
            1 TITL Records
            """;

        var result = await CallXrefs(new SelectTargetsTool(_sessions.Open(ged), new ToolGate()), "[\"@I1@\"]");

        var root = result.StructuredContent!.Value;
        Assert.DoesNotContain(root.GetProperty("targets").EnumerateArray(), t => t.GetProperty("xref").GetString() == "@I1@");
        Assert.Equal(["@I1@"], root.GetProperty("xrefsWithoutGaps").EnumerateArray().Select(x => x.GetString()!));
    }

    [Fact]
    public async Task Draw_ManWithNoOtherGap_StillGetsNoBiographyCard()
    {
        var result = await Call(XrefTool(), "50", "[\"Ashworth\"]");

        Assert.DoesNotContain(result.StructuredContent!.Value.GetProperty("targets").EnumerateArray(),
            t => t.GetProperty("xref").GetString() == "@I10@");
    }

    [Fact]
    public async Task Xrefs_PersonWithSeveralGaps_YieldsOneTargetPerGap()
    {
        // @I14@ has both parents recorded, an inexact birth, and no spouse family.
        var result = await CallXrefs(XrefTool(), "[\"@I14@\"]");

        var root = result.StructuredContent!.Value;
        var cardTypes = root.GetProperty("targets").EnumerateArray()
            .Select(t => t.GetProperty("cardType").GetString()!).ToList();
        Assert.Contains("New spouse", cardTypes);
        Assert.Contains("Enrich person", cardTypes);
        Assert.All(root.GetProperty("targets").EnumerateArray(),
            t => Assert.Equal("@I14@", t.GetProperty("xref").GetString()));
        Assert.Equal(0, root.GetProperty("xrefsWithoutGaps").GetArrayLength());
    }

    [Fact]
    public async Task Xrefs_TargetRecords_CarryTheSameShapeAsTheRandomDraw()
    {
        var result = await CallXrefs(XrefTool(), "[\"@I14@\"]");

        foreach (var target in result.StructuredContent!.Value.GetProperty("targets").EnumerateArray())
        {
            Assert.True(target.TryGetProperty("name", out _));
            Assert.True(target.TryGetProperty("surname", out _));
            Assert.True(target.TryGetProperty("nominalPoints", out _));
            Assert.True(target.TryGetProperty("score", out _));
            Assert.True(target.GetProperty("difficulty").TryGetProperty("band", out _));
            Assert.Equal(JsonValueKind.Array, target.GetProperty("possibleDuplicateOf").ValueKind);
            Assert.True(target.TryGetProperty("possibleDuplicateCount", out _));
        }
    }

    [Fact]
    public async Task Xrefs_UnknownXref_IsAnErrorNamingIt()
    {
        var result = await CallXrefs(XrefTool(), "[\"@I10@\", \"@I99@\"]");

        Assert.True(result.IsError);
        Assert.Contains("@I99@ is not a person in this document", ErrorText(result));
    }

    [Fact]
    public async Task Xrefs_CombinedWithCountOrSurnames_IsRejected()
    {
        var result = await XrefTool().HandleAsync(Json("5"), default, Json("[\"@I10@\"]"), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains("xrefs cannot be combined with people or surnames", ErrorText(result));
    }

    [Theory]
    [InlineData("[]", "xrefs must contain 1 to")]
    [InlineData("\"@I10@\"", "xrefs must be an array")]
    [InlineData("[\"I10\"]", "xrefs[0] must be an xref")]
    public async Task Xrefs_BadShape_IsRejectedByFieldName(string xrefs, string expected)
    {
        var result = await CallXrefs(XrefTool(), xrefs);

        Assert.True(result.IsError);
        Assert.Contains(expected, ErrorText(result));
    }

    const string LateMarriageGed = """
        0 HEAD
        1 GEDC
        2 VERS 5.5.1
        0 @I1@ INDI
        1 NAME John /Ashworth/
        1 SEX M
        1 BIRT
        2 PLAC Duluth, Minnesota
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Mary /Smith/
        1 SEX F
        1 BIRT
        2 DATE 1 JAN 1896
        1 FAMS @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 MARR
        2 DATE 17 MAR 1942
        """;

    static List<JsonElement> Cards(CallToolResult result, string property) =>
        [.. result.StructuredContent!.Value.GetProperty(property).EnumerateArray()
            .Where(card => card.GetProperty("cardType").GetString() == "New child")];

    [Theory]
    [InlineData(null, true)]
    [InlineData(47, true)]
    [InlineData(46, false)]
    public async Task MaxMotherAgeAtMarriage_SetsTheAgeAtWhichANewChildCardIsWithheld(int? maxAge, bool drawn)
    {
        var tool = new SelectTargetsTool(_sessions.Open(LateMarriageGed), new ToolGate());
        var arguments = new SelectTargetsArguments
        {
            People = Json("5"),
            Surnames = Json("[\"Ashworth\"]"),
            MaxMotherAgeAtMarriage = maxAge is null ? default : Json(maxAge.Value.ToString()),
        };

        var result = await tool.HandleAsync(arguments, CancellationToken.None);

        Assert.NotEqual(true, result.IsError);
        Assert.Equal(drawn ? 1 : 0, Cards(result, "targets").Count);
        Assert.Equal(drawn ? 0 : 1, Cards(result, "suppressedCards").Count);
    }

    [Fact]
    public async Task IncludeSuppressed_DrawsTheWithheldCardForAnExplicitXref()
    {
        var tool = new SelectTargetsTool(_sessions.Open(LateMarriageGed), new ToolGate());
        var withheld = new SelectTargetsArguments { Xrefs = Json("[\"@I1@\"]"), MaxMotherAgeAtMarriage = Json("45") };

        var plain = await tool.HandleAsync(withheld, CancellationToken.None);
        var forced = await tool.HandleAsync(withheld with { IncludeSuppressed = Json("true") }, CancellationToken.None);

        Assert.Equal("wife aged 46 at marriage (born 1 JAN 1896, married 17 MAR 1942), at or past maxMotherAgeAtMarriage 45",
            Assert.Single(Cards(plain, "suppressedCards")).GetProperty("reason").GetString());
        Assert.Single(Cards(forced, "targets"));
        Assert.Empty(Cards(forced, "suppressedCards"));
    }

    [Theory]
    [InlineData("{\"includeSuppressed\":true}", "includeSuppressed needs xrefs")]
    [InlineData("{\"maxMotherAgeAtMarriage\":\"50\"}", "maxMotherAgeAtMarriage must be an integer between 1 and 150")]
    [InlineData("{\"minMarriageYears\":-1}", "minMarriageYears must be an integer between 0 and 100")]
    public async Task NewChildArguments_BadValues_AreRejectedByFieldName(string extra, string expected)
    {
        var values = Json(extra);
        var arguments = new SelectTargetsArguments
        {
            People = Json("5"),
            Surnames = Json("[\"Ashworth\"]"),
            IncludeSuppressed = values.TryGetProperty("includeSuppressed", out var include) ? include : default,
            MaxMotherAgeAtMarriage = values.TryGetProperty("maxMotherAgeAtMarriage", out var maxAge) ? maxAge : default,
            MinMarriageYears = values.TryGetProperty("minMarriageYears", out var minYears) ? minYears : default,
        };

        var result = await Tool().HandleAsync(arguments, CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains(expected, ErrorText(result));
    }

    // A bearer husband and his married-in wife (@F1@), and a bearer daughter with a husband of another surname (@F2@).
    const string StudyGed = """
        0 HEAD
        1 GEDC
        2 VERS 5.5.1
        0 @I1@ INDI
        1 NAME Amos /Ashworth/
        1 SEX M
        1 BIRT
        2 PLAC Salem, Oregon
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Ruth /Holt/
        1 SEX F
        1 BIRT
        2 PLAC Salem, Oregon
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Ada /Ashworth/
        1 SEX F
        1 BIRT
        2 PLAC Salem, Oregon
        1 FAMS @F2@
        0 @I4@ INDI
        1 NAME Eli /Pike/
        1 SEX M
        1 BIRT
        2 PLAC Salem, Oregon
        1 FAMS @F2@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        0 @F2@ FAM
        1 HUSB @I4@
        1 WIFE @I3@
        """;

    static List<(string Xref, string CardType)> CardList(CallToolResult result, string property) =>
        [.. result.StructuredContent!.Value.GetProperty(property).EnumerateArray()
            .Select(card => (card.GetProperty("xref").GetString()!, card.GetProperty("cardType").GetString()!))];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StudySurnames_WithholdTheCardsOutsideTheStudysScope_WithReasons(bool explicitPeople)
    {
        var tool = new SelectTargetsTool(_sessions.Open(StudyGed), new ToolGate());
        var arguments = explicitPeople
            ? new SelectTargetsArguments { Xrefs = Json("[\"@I1@\",\"@I2@\",\"@I3@\",\"@I4@\"]") }
            : new SelectTargetsArguments { People = Json("50"), Surnames = Json("[\"Ashworth\"]") };

        var result = await tool.HandleAsync(arguments with { StudySurnames = Json("[\"Ashworth\"]") }, CancellationToken.None);

        Assert.NotEqual(true, result.IsError);
        var withheld = CardList(result, "suppressedCards");
        Assert.Equal(
            [("@I2@", "New parent"), ("@I3@", "New child"), ("@I4@", "Biography"), ("@I4@", "New parent")],
            withheld.Order());
        Assert.All(result.StructuredContent!.Value.GetProperty("suppressedCards").EnumerateArray(),
            card => Assert.StartsWith("out of study scope: ", card.GetProperty("reason").GetString()));
        var dealt = CardList(result, "targets");
        Assert.Empty(dealt.Intersect(withheld));
        Assert.Equal(["Enrich person"], dealt.Where(c => c.Xref == "@I4@").Select(c => c.CardType));
        Assert.Contains(("@I1@", "New child"), dealt);
    }

    [Fact]
    public async Task WithoutStudySurnames_TheSameDrawDealsAsItAlwaysHas()
    {
        var result = await new SelectTargetsTool(_sessions.Open(StudyGed), new ToolGate())
            .HandleAsync(new SelectTargetsArguments { People = Json("50"), Surnames = Json("[\"Ashworth\"]") }, CancellationToken.None);

        Assert.Empty(result.StructuredContent!.Value.GetProperty("suppressedCards").EnumerateArray());
        Assert.Contains(("@I4@", "Biography"), CardList(result, "targets"));
    }

    [Theory]
    [InlineData("[]", "studySurnames must list at least one surname")]
    [InlineData("\"Ashworth\"", "studySurnames must be an array")]
    [InlineData("[\" \"]", "studySurnames[0] must be a non-blank string")]
    public async Task StudySurnames_BadShape_IsRejectedByFieldName(string studySurnames, string expected)
    {
        var arguments = new SelectTargetsArguments { Xrefs = Json("[\"@I1@\"]"), StudySurnames = Json(studySurnames) };

        var result = await Tool().HandleAsync(arguments, CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains(expected, ErrorText(result));
    }

    [Fact]
    public async Task ScopeXrefs_DealOnlyToTheListedPeople()
    {
        var tool = new SelectTargetsTool(_sessions.Open(StudyGed), new ToolGate());

        var result = await tool.HandleAsync(new SelectTargetsArguments
        {
            Xrefs = Json("[\"@I1@\",\"@I2@\",\"@I3@\",\"@I4@\"]"), ScopeXrefs = Json("[\"@I1@\",\"@I2@\"]"),
        }, CancellationToken.None);

        Assert.NotEqual(true, result.IsError);
        Assert.All(CardList(result, "targets"), card => Assert.Contains(card.Xref, new[] { "@I1@", "@I2@" }));
        var withheld = result.StructuredContent!.Value.GetProperty("suppressedCards").EnumerateArray()
            .Where(card => card.GetProperty("xref").GetString() is "@I3@" or "@I4@").ToList();
        Assert.NotEmpty(withheld);
        Assert.All(withheld, card => Assert.Equal("out of study scope: not one of the study's people", card.GetProperty("reason").GetString()));
    }

    [Fact]
    public async Task ScopeXrefs_NeedXrefs()
    {
        var result = await Tool().HandleAsync(
            new SelectTargetsArguments { People = Json("5"), Surnames = Json("[\"Ashworth\"]"), ScopeXrefs = Json("[\"@I1@\"]") }, CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains("scopeXrefs needs xrefs", ErrorText(result));
    }

    [Fact]
    public async Task ScopeXrefs_CannotBeCombinedWithStudySurnames()
    {
        var result = await Tool().HandleAsync(new SelectTargetsArguments
        {
            Xrefs = Json("[\"@I1@\"]"), StudySurnames = Json("[\"Ashworth\"]"), ScopeXrefs = Json("[\"@I1@\"]"),
        }, CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains("give studySurnames or scopeXrefs, not both", ErrorText(result));
    }

    [Theory]
    [InlineData("""{"people":5,"surnames":["Ashworth"],"belowQuay":3}""", "belowQuay needs xrefs")]
    [InlineData("""{"xrefs":["@I1@"],"belowQuay":4}""", "belowQuay must be an integer between 1 and 3")]
    [InlineData("""{"xrefs":["@I1@"],"belowQuay":"3"}""", "belowQuay must be an integer between 1 and 3")]
    public async Task BelowQuay_IsRefusedWithoutXrefsOrOutOfRange(string arguments, string expected)
    {
        var json = JsonDocument.Parse(arguments).RootElement;
        JsonElement Field(string name) => json.TryGetProperty(name, out var value) ? value.Clone() : default;

        var result = await Tool().HandleAsync(new SelectTargetsArguments
        {
            People = Field("people"), Surnames = Field("surnames"), Xrefs = Field("xrefs"), BelowQuay = Field("belowQuay"),
        }, CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains(expected, ErrorText(result));
    }

    // Births the owner stated exactly, at QUAY 1; each person has an exact burial cited at QUAY 3, and no family.
    const string OwnerStatedLine = """
        0 HEAD
        1 GEDC
        2 VERS 5.5.1
        0 @I1@ INDI
        1 NAME Ruth /Ashby/
        1 SEX F
        1 BIRT
        2 DATE 2 FEB 1800
        2 PLAC Salem, Massachusetts
        2 SOUR @S1@
        3 QUAY 1
        1 BURI
        2 DATE 9 SEP 1870
        2 PLAC Salem, Massachusetts
        2 SOUR @S2@
        3 QUAY 3
        0 @I2@ INDI
        1 NAME John /Ashby/
        1 SEX M
        1 BIRT
        2 DATE 3 MAR 1770
        2 PLAC Salem, Massachusetts
        2 SOUR @S1@
        3 QUAY 1
        1 BURI
        2 DATE 4 APR 1840
        2 PLAC Salem, Massachusetts
        2 SOUR @S2@
        3 QUAY 3
        0 @I3@ INDI
        1 NAME Eli /Pike/
        1 SEX M
        1 BIRT
        2 DATE 5 MAY 1772
        2 PLAC Salem, Massachusetts
        2 SOUR @S1@
        3 QUAY 1
        1 BURI
        2 DATE 6 JUN 1841
        2 PLAC Salem, Massachusetts
        2 SOUR @S2@
        3 QUAY 3
        0 @S1@ SOUR
        1 TITL Statement of the tree's owner
        0 @S2@ SOUR
        1 TITL Salem burial register
        0 TRLR
        """;

    [Fact]
    public async Task BelowQuay_DealsEachScopedOwnerStatedBirthAnEnrichPersonCard_AndNoOneOutsideTheScope()
    {
        var tool = new SelectTargetsTool(_sessions.Open(OwnerStatedLine), new ToolGate());
        async Task<List<(string Xref, string Fact)>> ListedFacts(string? belowQuay)
        {
            var result = await tool.HandleAsync(new SelectTargetsArguments
            {
                Xrefs = Json("[\"@I1@\",\"@I2@\",\"@I3@\"]"), ScopeXrefs = Json("[\"@I1@\",\"@I2@\"]"),
                BelowQuay = belowQuay is null ? default : Json(belowQuay),
            }, CancellationToken.None);
            return [.. result.StructuredContent!.Value.GetProperty("targets").EnumerateArray()
                .Where(t => t.GetProperty("cardType").GetString() == "Enrich person")
                .SelectMany(t => t.GetProperty("enrichments").EnumerateArray()
                    .Select(e => (t.GetProperty("xref").GetString()!, e.GetProperty("fact").GetString()!)))];
        }

        Assert.Empty(await ListedFacts(null));
        Assert.Equal([("@I1@", "Birth"), ("@I2@", "Birth")], await ListedFacts("3"));
    }

    [Fact]
    public void Constructor_RejectsNullDependencies()
    {
        Assert.Throws<ArgumentNullException>(() => new SelectTargetsTool(null!, new ToolGate()));
        Assert.Throws<ArgumentNullException>(() => new SelectTargetsTool(_sessions.Open(Ged), null!));
    }
}
