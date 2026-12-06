using System.Text.Json;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

public class PriceCardsToolTests : IDisposable
{
    readonly TempDocumentSessions _sessions = new();
    readonly string _dir = Directory.CreateTempSubdirectory("gedfire-price-cards-tests-").FullName;

    public void Dispose()
    {
        _sessions.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    // Amos bears the study surname and Ruth married him; Hattie bears none; Ada bears it but married Ned, who does not.
    const string Ged = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Amos /Ashworth/
        1 SEX M
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Ruth /Holt/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Hattie /Pike/
        1 SEX F
        0 @I4@ INDI
        1 NAME Ned /Holt/
        1 SEX M
        1 FAMS @F2@
        0 @I5@ INDI
        1 NAME Ada /Ashworth/
        1 SEX F
        1 FAMS @F2@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        0 @F2@ FAM
        1 HUSB @I4@
        1 WIFE @I5@
        0 @S1@ SOUR
        1 TITL Town register
        0 TRLR
        """;

    const string Cards = """
        [
          { "xref": "@I3@", "class": "biography", "points": 3 },
          { "xref": "@I3@", "class": "new-spouse", "points": 6 },
          { "xref": "@I2@", "class": "new-child", "family": "@F1@", "points": 5 },
          { "xref": "@I5@", "class": "new-child", "family": "@F2@", "points": 5 },
          { "xref": "@I2@", "class": "enrich-person", "points": 2, "bonus": 4 },
          { "xref": "@I2@", "class": "new-parent", "points": 10 },
          { "xref": "@I1@", "class": "new-parent", "points": 10 }
        ]
        """;

    static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    PriceCardsTool Tool() => new(_sessions.Open(Ged), new ToolGate());

    static async Task<CallToolResult> Price(PriceCardsTool tool, string cards, string studySurnames = """["Ashworth"]""") =>
        await tool.HandleAsync(new PriceCardsArguments(Json(cards), default, Json(studySurnames)), CancellationToken.None);

    static JsonElement[] Priced(CallToolResult result)
    {
        Assert.NotEqual(true, result.IsError);
        return [.. result.StructuredContent!.Value.GetProperty("cards").EnumerateArray()];
    }

    static string ErrorText(CallToolResult result)
    {
        Assert.True(result.IsError);
        return Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
    }

    [Fact]
    public async Task ABiographyAndANewSpouseCardOnSomeoneOutsideTheStudy_AreOutOfScope()
    {
        var priced = Priced(await Price(Tool(), Cards));

        foreach (var card in priced[..2])
        {
            Assert.Equal("@I3@", card.GetProperty("xref").GetString());
            Assert.False(card.GetProperty("inScope").GetBoolean());
            Assert.Equal(0, card.GetProperty("points").GetInt32());
            Assert.Equal("out of study scope: bears no study surname and is not married to someone who does",
                card.GetProperty("reason").GetString());
        }
    }

    [Fact]
    public async Task ANewChildCardForAFamilyWhoseHusbandBearsAStudySurname_KeepsItsPoints()
    {
        var card = Priced(await Price(Tool(), Cards))[2];

        Assert.Equal("new-child", card.GetProperty("class").GetString());
        Assert.True(card.GetProperty("inScope").GetBoolean());
        Assert.Equal(5, card.GetProperty("points").GetInt32());
        Assert.False(card.TryGetProperty("reason", out _));
    }

    [Fact]
    public async Task ANewChildCardForAFamilyWhoseHusbandDoesNot_IsOutOfScope()
    {
        var card = Priced(await Price(Tool(), Cards))[3];

        Assert.False(card.GetProperty("inScope").GetBoolean());
        Assert.Equal("out of study scope: @F2@ has no husband who bears a study surname, so its children would not bear one",
            card.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task APerGapEnrichCard_RepeatsItsPointsWithoutTheBonus()
    {
        var card = Priced(await Price(Tool(), Cards))[4];

        Assert.True(card.GetProperty("inScope").GetBoolean());
        Assert.Equal(2, card.GetProperty("points").GetInt32());
    }

    [Fact]
    public async Task TheScope_AgreesWithValidateChangesetsPointsPreview()
    {
        var session = _sessions.Open(Ged, out string gedPath);
        var priced = Priced(await new PriceCardsTool(session, new ToolGate()).HandleAsync(
            new PriceCardsArguments(Json(Cards), default, Json("""["Ashworth"]""")), CancellationToken.None));

        string changeset = Path.Combine(_dir, "changeset.json");
        File.WriteAllText(changeset, """
            { "items": [ { "item": 1, "ops": [
              { "op": "createOrUpdateVital", "record": "@I1@", "fact": "OCCU", "value": "Farmer",
                "citations": [{ "source": "@S1@", "page": "p. 2", "quay": 2 }] } ] } ] }
            """);
        var validated = await new ValidateChangesetTool(gedPath, new ToolGate()).HandleAsync(
            new ValidateChangesetArguments(changeset, "all", Json(Cards)) { StudySurnames = Json("""["Ashworth"]""") },
            CancellationToken.None);
        var outOfScope = validated.StructuredContent!.Value.GetProperty("pointsPreview").GetProperty("notClosed").EnumerateArray()
            .Select(c => c.GetProperty("reason").GetString()!)
            .Where(reason => reason.StartsWith("out of study scope: ", StringComparison.Ordinal))
            .ToList();

        Assert.Equal(outOfScope, priced.Where(c => !c.GetProperty("inScope").GetBoolean()).Select(c => c.GetProperty("reason").GetString()!));
        Assert.Equal(4, outOfScope.Count);
    }

    [Fact]
    public async Task CardsPath_ReadsTheCardsFromAFile()
    {
        string path = Path.Combine(_dir, "cards.json");
        File.WriteAllText(path, $$"""{ "cards": {{Cards}} }""");

        var result = await Tool().HandleAsync(
            new PriceCardsArguments(default, Json(JsonSerializer.Serialize(path)), Json("""["Ashworth"]""")), CancellationToken.None);

        Assert.Equal(7, Priced(result).Length);
    }

    [Fact]
    public async Task ACardWhoseXrefIsNotAPerson_FailsTheCallNamingIt() =>
        Assert.Contains("cards[1].xref @I9@ is not a person in the document",
            ErrorText(await Price(Tool(), """[ { "xref": "@I1@", "class": "biography", "points": 3 }, { "xref": "@I9@", "class": "biography", "points": 3 } ]""")));

    [Fact]
    public async Task StudySurnames_IsRequired()
    {
        var result = await Tool().HandleAsync(new PriceCardsArguments(Json(Cards), default, default), CancellationToken.None);

        Assert.Contains("studySurnames is required", ErrorText(result));
    }

    [Fact]
    public async Task NoCards_IsRefused() =>
        Assert.Contains("give cards or cardsPath", ErrorText(await Price(Tool(), "[]")));
}
