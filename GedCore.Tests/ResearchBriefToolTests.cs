using System.Text.Json;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

public class ResearchBriefToolTests : IDisposable
{
    readonly TempDocumentSessions _sessions = new();

    public void Dispose() => _sessions.Dispose();

    // @I1@ has kin, a note, a family note, a missing death, an identical twin
    // @I20@, and a death recorded before his birth (a standing GEN101 finding).
    const string Ged = """
        0 HEAD
        1 GEDC
        2 VERS 5.5.1
        0 @I1@ INDI
        1 NAME John /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE 1848
        2 PLAC Boone County, Iowa
        1 DEAT
        2 DATE 1840
        1 NOTE Check the 1885 state census next.
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Mary /Ashworth/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Thomas /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE 1872
        1 FAMC @F1@
        0 @I20@ INDI
        1 NAME John /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE 1848
        2 PLAC Boone County, Iowa
        1 DEAT
        2 DATE 1840
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        1 MARR
        2 DATE 1870
        1 NOTE The witness is worth tracing.
        """;

    ResearchBriefTool Tool()
    {
        var session = _sessions.Open(Ged, out string path);
        return new ResearchBriefTool(session, new ToolGate(), path, Path.GetDirectoryName(path)!);
    }

    static string ErrorText(CallToolResult result) => ((TextContentBlock)result.Content[0]).Text;

    [Fact]
    public void Constructor_RejectsNullOrEmptyDependencies()
    {
        var session = _sessions.Open(Ged, out string path);
        Assert.Throws<ArgumentNullException>(() => new ResearchBriefTool(null!, new ToolGate(), path, "media"));
        Assert.Throws<ArgumentNullException>(() => new ResearchBriefTool(session, null!, path, "media"));
        Assert.Throws<ArgumentException>(() => new ResearchBriefTool(session, new ToolGate(), "", "media"));
        Assert.Throws<ArgumentException>(() => new ResearchBriefTool(session, new ToolGate(), path, ""));
    }

    [Fact]
    public async Task ResearchBrief_CarriesEverySectionInOneResponse()
    {
        var result = await Tool().HandleAsync("@I1@", null, CancellationToken.None);

        Assert.NotEqual(true, result.IsError);
        var root = result.StructuredContent!.Value;
        Assert.Equal("@I1@", root.GetProperty("xref").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("cardType").ValueKind);

        Assert.Equal("John Ashworth", root.GetProperty("person").GetProperty("name").GetString());

        var kin = root.GetProperty("kin");
        Assert.Equal(0, kin.GetProperty("parents").GetArrayLength());
        Assert.Equal("@I2@", kin.GetProperty("spouses")[0].GetProperty("spouse").GetProperty("xref").GetString());
        Assert.Equal("1870", kin.GetProperty("spouses")[0].GetProperty("marriageDate").GetString());
        Assert.Equal("@I3@", kin.GetProperty("children")[0].GetProperty("xref").GetString());

        Assert.True(root.GetProperty("gaps").GetArrayLength() > 0);

        Assert.Equal("@I20@", root.GetProperty("possibleDuplicateOf")[0].GetProperty("xref").GetString());
        Assert.Equal(1, root.GetProperty("possibleDuplicateCount").GetInt32());

        // The death recorded before the birth is a standing GEN101 finding.
        var plausibility = root.GetProperty("plausibility");
        Assert.Contains(plausibility.EnumerateArray(),
            f => f.GetProperty("code").GetString() == "GEN101" && f.GetProperty("xref").GetString() == "@I1@");

        var notes = root.GetProperty("notes");
        Assert.Equal("Check the 1885 state census next.", notes.GetProperty("person")[0].GetString());
        Assert.Equal("@F1@", notes.GetProperty("families")[0].GetProperty("xref").GetString());

        Assert.Equal(JsonValueKind.Null, root.GetProperty("emphasis").ValueKind);
    }

    [Fact]
    public async Task ResearchBrief_CardTypeIsNormalizedAndAddsEmphasis()
    {
        var result = await Tool().HandleAsync("@I1@", "Enrich Death", CancellationToken.None);

        Assert.NotEqual(true, result.IsError);
        var root = result.StructuredContent!.Value;
        Assert.Equal("enrich-death", root.GetProperty("cardType").GetString());
        Assert.NotEqual(JsonValueKind.Null, root.GetProperty("emphasis").ValueKind);
    }

    [Fact]
    public async Task ResearchBrief_UnknownCardType_IsAnErrorListingTheAcceptedOnes()
    {
        var result = await Tool().HandleAsync("@I1@", "enrich-burial", CancellationToken.None);

        Assert.Equal(true, result.IsError);
        Assert.StartsWith("cardType must be one of new-parent, new-spouse, new-child", ErrorText(result));
        Assert.Contains("\"enrich-burial\"", ErrorText(result));
    }

    [Fact]
    public async Task ResearchBrief_UnknownXref_IsAnErrorNamingTheXref()
    {
        var result = await Tool().HandleAsync("@I99@", null, CancellationToken.None);

        Assert.Equal(true, result.IsError);
        Assert.Equal("xref: @I99@ is not a person in this document.", ErrorText(result));
    }

    [Fact]
    public async Task ResearchBrief_FamilyXref_IsAnError()
    {
        var result = await Tool().HandleAsync("@F1@", null, CancellationToken.None);

        Assert.Equal(true, result.IsError);
        Assert.Equal("xref: @F1@ is not a person in this document.", ErrorText(result));
    }

    [Fact]
    public async Task ResearchBrief_BlankXref_IsAnError()
    {
        var result = await Tool().HandleAsync("  ", null, CancellationToken.None);

        Assert.Equal(true, result.IsError);
        Assert.StartsWith("xref must be a non-blank person xref", ErrorText(result));
    }

    [Fact]
    public async Task ResearchBrief_IsDeterministic()
    {
        var tool = Tool();

        var first = await tool.HandleAsync("@I1@", "enrich-person", CancellationToken.None);
        var second = await tool.HandleAsync("@I1@", "enrich-person", CancellationToken.None);

        Assert.Equal(
            first.StructuredContent!.Value.GetRawText(),
            second.StructuredContent!.Value.GetRawText());
    }

    // Ann Ashworth's household in a study of the Ashworths: her parents John and Mary, her brother Thomas, and her
    // husband Peter Underhill, who bears no study surname and whose father Ralph is outside the study.
    const string Household = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME John /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE 1800
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Mary /Ashworth/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Thomas /Ashworth/
        1 SEX M
        1 BIRT
        2 DATE 1830
        1 FAMC @F1@
        0 @I4@ INDI
        1 NAME Ann /Ashworth/
        1 SEX F
        1 BIRT
        2 DATE 1832
        1 FAMC @F1@
        1 FAMS @F2@
        0 @I7@ INDI
        1 NAME Peter /Underhill/
        1 SEX M
        1 BIRT
        2 DATE 1828
        1 FAMS @F2@
        1 FAMC @F3@
        0 @I8@ INDI
        1 NAME Ralph /Underhill/
        1 SEX M
        1 FAMS @F3@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        1 CHIL @I4@
        0 @F2@ FAM
        1 HUSB @I7@
        1 WIFE @I4@
        0 @F3@ FAM
        1 HUSB @I8@
        1 CHIL @I7@
        0 TRLR
        """;

    static readonly JsonElement Ashworth = JsonSerializer.SerializeToElement(new[] { "Ashworth" });

    async Task<(JsonElement Brief, SelectTargetsTool Targets, string Path)> HouseholdBrief(JsonElement studySurnames)
    {
        var session = _sessions.Open(Household, out string path);
        var brief = await new ResearchBriefTool(session, new ToolGate(), path, Path.GetDirectoryName(path)!).HandleAsync(
            new ResearchBriefArguments("@I4@") { Household = JsonSerializer.SerializeToElement(true), StudySurnames = studySurnames },
            CancellationToken.None);
        Assert.NotEqual(true, brief.IsError);
        return (brief.StructuredContent!.Value, new SelectTargetsTool(session, new ToolGate()), path);
    }

    [Fact]
    public async Task AHousehold_DealsEachRelativeExactlyTheCardsSelectTargetsDealsThemAlone_InKinsOrder()
    {
        var (brief, targets, _) = await HouseholdBrief(Ashworth);

        var household = brief.GetProperty("household").EnumerateArray().ToList();
        Assert.Equal(
            [("@I1@", "parent"), ("@I2@", "parent"), ("@I3@", "sibling"), ("@I7@", "spouse")],
            household.Select(m => (m.GetProperty("xref").GetString(), m.GetProperty("relation").GetString())));
        foreach (var member in household)
        {
            var alone = (await targets.HandleAsync(new SelectTargetsArguments
            {
                Xrefs = JsonSerializer.SerializeToElement(new[] { member.GetProperty("xref").GetString() }), StudySurnames = Ashworth,
            }, CancellationToken.None)).StructuredContent!.Value;
            Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(
                System.Text.Json.Nodes.JsonNode.Parse(alone.GetProperty("targets").GetRawText()),
                System.Text.Json.Nodes.JsonNode.Parse(member.GetProperty("cards").GetRawText())));
            Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(
                System.Text.Json.Nodes.JsonNode.Parse(alone.GetProperty("suppressedCards").GetRawText()),
                System.Text.Json.Nodes.JsonNode.Parse(member.GetProperty("suppressedCards").GetRawText())));
        }
    }

    [Fact]
    public async Task AHusbandWhoBearsNoStudySurname_GetsOnlyAnEnrichPersonCard_AndTheTotalsSumTheScores()
    {
        var (brief, _, _) = await HouseholdBrief(Ashworth);

        var household = brief.GetProperty("household").EnumerateArray().ToList();
        var peter = household.Single(m => m.GetProperty("xref").GetString() == "@I7@");
        Assert.All(peter.GetProperty("cards").EnumerateArray(), c => Assert.Equal("Enrich person", c.GetProperty("cardType").GetString()));
        Assert.Contains(peter.GetProperty("suppressedCards").EnumerateArray(),
            s => s.GetProperty("cardType").GetString() == "New parent" && s.GetProperty("reason").GetString()!.StartsWith("out of study scope:"));

        var totals = brief.GetProperty("totals");
        int Sum(IEnumerable<JsonElement> cards) => cards.Sum(c => c.GetProperty("score").GetInt32());
        Assert.Equal(Sum(brief.GetProperty("gaps").EnumerateArray()), totals.GetProperty("personPoints").GetInt32());
        Assert.Equal(Sum(household.SelectMany(m => m.GetProperty("cards").EnumerateArray())), totals.GetProperty("householdPoints").GetInt32());
        Assert.Equal(household.Count(m => m.GetProperty("cards").GetArrayLength() > 0), totals.GetProperty("relativesWithCards").GetInt32());
    }

    [Fact]
    public async Task WithoutHousehold_TheBriefIsUnchanged_AndTheCallWritesNothing()
    {
        var session = _sessions.Open(Household, out string path);
        byte[] before = File.ReadAllBytes(path);
        var tool = new ResearchBriefTool(session, new ToolGate(), path, Path.GetDirectoryName(path)!);

        var plain = (await tool.HandleAsync("@I4@", null, CancellationToken.None)).StructuredContent!.Value;
        var priced = await tool.HandleAsync(
            new ResearchBriefArguments("@I4@") { Household = JsonSerializer.SerializeToElement(true), StudySurnames = Ashworth }, CancellationToken.None);

        Assert.NotEqual(true, priced.IsError);
        Assert.False(plain.TryGetProperty("household", out _));
        Assert.False(plain.TryGetProperty("totals", out _));
        Assert.Equal(before, File.ReadAllBytes(path));
    }

    // Sarah, her parents and her grandparents, every birth entered from the owner's statement; Eli Pike is no kin of hers.
    const string OwnerStated = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Sarah /Ashby/
        1 BIRT
        2 DATE 1802
        2 SOUR @S1@
        3 QUAY 2
        1 FAMC @F1@
        0 @I2@ INDI
        1 NAME John /Ashby/
        1 SEX M
        1 BIRT
        2 DATE 1775
        2 SOUR @S1@
        3 QUAY 2
        1 FAMC @F2@
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Mary /Cole/
        1 SEX F
        1 BIRT
        2 DATE 1778
        2 SOUR @S1@
        3 QUAY 2
        1 FAMC @F3@
        1 FAMS @F1@
        0 @I4@ INDI
        1 NAME Thomas /Ashby/
        1 SEX M
        1 BIRT
        2 DATE 1750
        2 SOUR @S1@
        3 QUAY 2
        1 FAMS @F2@
        0 @I5@ INDI
        1 NAME Ann /Reed/
        1 SEX F
        1 BIRT
        2 DATE 1752
        2 SOUR @S1@
        3 QUAY 2
        1 FAMS @F2@
        0 @I6@ INDI
        1 NAME Henry /Cole/
        1 SEX M
        1 BIRT
        2 DATE 1748
        2 SOUR @S1@
        3 QUAY 2
        1 FAMS @F3@
        0 @I7@ INDI
        1 NAME Jane /Pike/
        1 SEX F
        1 BIRT
        2 DATE 1751
        2 SOUR @S1@
        3 QUAY 2
        1 FAMS @F3@
        0 @I8@ INDI
        1 NAME Eli /Pike/
        1 SEX M
        1 BIRT
        2 DATE 1770
        0 @F1@ FAM
        1 HUSB @I2@
        1 WIFE @I3@
        1 CHIL @I1@
        0 @F2@ FAM
        1 HUSB @I4@
        1 WIFE @I5@
        1 CHIL @I2@
        0 @F3@ FAM
        1 HUSB @I6@
        1 WIFE @I7@
        1 CHIL @I3@
        0 @S1@ SOUR
        1 TITL Statement of the tree's owner
        0 TRLR
        """;

    [Fact]
    public async Task Generations_ListTheAncestors_WhoseScopeDealsEachStatedBirthItsCard_AndNoOneElseACard()
    {
        var session = _sessions.Open(OwnerStated, out string path);
        var brief = await new ResearchBriefTool(session, new ToolGate(), path, Path.GetDirectoryName(path)!).HandleAsync(
            new ResearchBriefArguments("@I1@") { Generations = JsonSerializer.SerializeToElement(new { direction = "ancestors", count = 2 }) },
            CancellationToken.None);

        var ancestors = brief.StructuredContent!.Value.GetProperty("generations").GetProperty("people").EnumerateArray()
            .Select(p => (p.GetProperty("xref").GetString()!, p.GetProperty("generation").GetInt32())).ToList();
        Assert.Equal([("@I2@", 1), ("@I3@", 1), ("@I4@", 2), ("@I5@", 2), ("@I6@", 2), ("@I7@", 2)], ancestors);

        string[] scope = [.. ancestors.Select(a => a.Item1)];
        var dealt = (await new SelectTargetsTool(session, new ToolGate()).HandleAsync(new SelectTargetsArguments
        {
            Xrefs = JsonSerializer.SerializeToElement(scope.Append("@I8@")),
            ScopeXrefs = JsonSerializer.SerializeToElement(scope),
        }, CancellationToken.None)).StructuredContent!.Value;

        var cards = dealt.GetProperty("targets").EnumerateArray()
            .Select(t => (Xref: t.GetProperty("xref").GetString()!, Type: t.GetProperty("cardType").GetString()!)).ToList();
        Assert.All(scope, xref => Assert.Contains((xref, "Enrich person"), cards));
        Assert.DoesNotContain(cards, c => c.Xref == "@I8@");
        Assert.All(dealt.GetProperty("suppressedCards").EnumerateArray().Where(s => s.GetProperty("xref").GetString() == "@I8@"),
            s => Assert.StartsWith("out of study scope: ", s.GetProperty("reason").GetString()));
    }

    [Fact]
    public async Task BelowQuay_ListsTheLowGradedFactsOnThePersonsAndTheHouseholdsCards()
    {
        var session = _sessions.Open(OwnerStated, out string path);
        var brief = (await new ResearchBriefTool(session, new ToolGate(), path, Path.GetDirectoryName(path)!).HandleAsync(
            new ResearchBriefArguments("@I2@") { Household = JsonSerializer.SerializeToElement(true), BelowQuay = JsonSerializer.SerializeToElement(3) },
            CancellationToken.None)).StructuredContent!.Value;

        static int? BirthFloor(JsonElement cards) => cards.EnumerateArray()
            .Single(c => c.GetProperty("cardType").GetString() == "Enrich person").GetProperty("enrichments").EnumerateArray()
            .Single(e => e.GetProperty("fact").GetString() == "Birth").GetProperty("belowQuay").GetInt32();
        Assert.Equal(3, BirthFloor(brief.GetProperty("gaps")));
        var father = brief.GetProperty("household").EnumerateArray().Single(m => m.GetProperty("xref").GetString() == "@I4@");
        Assert.Equal(3, BirthFloor(father.GetProperty("cards")));
    }

    [Fact]
    public async Task BelowQuay_OutOfRange_IsRejectedByFieldName()
    {
        var result = await Tool().HandleAsync(
            new ResearchBriefArguments("@I1@") { BelowQuay = JsonSerializer.SerializeToElement(0) }, CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains("belowQuay must be an integer between 1 and 3", ErrorText(result));
    }

    [Theory]
    [InlineData("""{"direction":"sideways","count":2}""", "generations.direction is required")]
    [InlineData("""{"direction":"ancestors"}""", "generations.count is required")]
    [InlineData("""{"direction":"ancestors","count":0}""", "generations.count must be an integer between 1 and 30")]
    [InlineData("""{"direction":"ancestors","count":2,"depth":3}""", "generations.depth is not a field")]
    public async Task Generations_BadShape_IsRejectedByFieldName(string generations, string expected)
    {
        var result = await Tool().HandleAsync(
            new ResearchBriefArguments("@I1@") { Generations = JsonDocument.Parse(generations).RootElement.Clone() }, CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains(expected, ErrorText(result));
    }

    [Fact]
    public void ToMcpServerTool_IsAdvertisedReadOnlyAndIdempotent()
    {
        var tool = Tool().ToMcpServerTool();

        Assert.Equal("research_brief", tool.ProtocolTool.Name);
        Assert.True(tool.ProtocolTool.Annotations!.ReadOnlyHint);
        Assert.False(tool.ProtocolTool.Annotations.DestructiveHint);
        Assert.True(tool.ProtocolTool.Annotations.IdempotentHint);
    }
}
