using System.Text.Json;
using GedCore.Ged70;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

/// <summary>validate_changeset's and apply_changeset's earned: every card a changeset earns, drawn or not.</summary>
public class ValidateChangesetEarnedTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("gedfire-earned-tests-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    const string Records = """
        0 @I1@ INDI
        1 NAME John /Ash/
        1 SEX M
        1 BIRT
        2 DATE 1 JAN 1850
        2 PLAC Salem, Essex, Massachusetts
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Mary /Wood/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Ruth /Ash/
        1 SEX F
        1 FAMC @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        """;

    const string AddPhilip = """
        { "items": [ { "item": 1, "people": [ { "xref": "@NewI1@", "name": "Philip /Ash/", "sex": "M" } ],
          "ops": [ { "op": "createOrUpdateChild", "family": "@F1@", "child": "@NewI1@",
                     "familyCitations": [{ "source": "@S1@", "page": "p. 3", "quay": 2 }] } ] } ] }
        """;

    string WriteGed()
    {
        string path = Path.Combine(_dir, "tree.ged");
        string text = "0 HEAD\n1 GEDC\n2 VERS 7.0\n" + Records.ReplaceLineEndings("\n").Trim() + "\n0 @S1@ SOUR\n1 TITL Town register\n0 TRLR\n";
        using var stream = File.Create(path);
        Ged70Formatter.Write(Ged70Parser.Parse(text), stream);
        return path;
    }

    string WriteChangeset(string json, string name = "changeset.json")
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, json);
        return path;
    }

    static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    static JsonElement Structured(CallToolResult result) => result.StructuredContent!.Value;

    static string ErrorText(CallToolResult result)
    {
        Assert.True(result.IsError);
        return Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
    }

    async Task<JsonElement> Validate(string ged, ValidateChangesetArguments arguments)
    {
        var result = await new ValidateChangesetTool(ged, new ToolGate()).HandleAsync(arguments, CancellationToken.None);
        Assert.NotEqual(true, result.IsError);
        Assert.True(Structured(result).GetProperty("success").GetBoolean(), Structured(result).ToString());
        return Structured(result);
    }

    async Task<JsonElement> Apply(string ged, ApplyChangesetArguments arguments)
    {
        var result = await new ApplyChangesetTool(ged, new ToolGate(), readOnly: false).HandleAsync(arguments, CancellationToken.None);
        Assert.NotEqual(true, result.IsError);
        Assert.True(Structured(result).GetProperty("success").GetBoolean(), Structured(result).ToString());
        return Structured(result);
    }

    static List<(string? Class, string? Xref, int Points)> Cards(JsonElement result) =>
        [.. result.GetProperty("earned").EnumerateArray().Select(c => (c.GetProperty("class").GetString(), c.GetProperty("xref").GetString(), c.GetProperty("points").GetInt32()))];

    [Fact]
    public async Task WithoutEarned_TheResultCarriesNoEarnedFields()
    {
        var result = await Validate(WriteGed(), new ValidateChangesetArguments(WriteChangeset(AddPhilip), "all"));

        Assert.False(result.TryGetProperty("earned", out _));
        Assert.False(result.TryGetProperty("earnedTotal", out _));
    }

    [Fact]
    public async Task ValidateNamesACreatedPersonByToken_AndApplyByTheMintedXref_OtherwiseAlike()
    {
        string ged = WriteGed();
        string changeset = WriteChangeset(AddPhilip);

        var validated = await Validate(ged, new ValidateChangesetArguments(changeset, "all") { Earned = Json("true"), StudySurnames = Json("""["Ash"]""") });
        var applied = await Apply(ged, new ApplyChangesetArguments(changeset, "all") { Earned = Json("true"), StudySurnames = Json("""["Ash"]""") });

        string philip = applied.GetProperty("mintedXrefs").GetProperty("@NewI1@").GetString()!;
        Assert.Equal([("new-child", "@I1@", 10)], Cards(validated));
        Assert.Equal(Cards(validated).Select(c => c with { Xref = c.Xref == "@NewI1@" ? philip : c.Xref }), Cards(applied));
        Assert.Equal(10, validated.GetProperty("earnedTotal").GetInt32());
        Assert.Equal(10, applied.GetProperty("earnedTotal").GetInt32());
        Assert.Contains(validated.GetProperty("earned").EnumerateArray(), c => c.GetProperty("wrote").GetString() == "CHIL @NewI1@ in @F1@");
    }

    [Fact]
    public async Task TheDigest_CarriesTheEarnedTotal()
    {
        var arguments = new ValidateChangesetArguments(WriteChangeset(AddPhilip), "all", ReportPath: Json(JsonSerializer.Serialize(Path.Combine(_dir, "report.json"))))
        {
            Earned = Json("true"), ScopeXrefs = Json("""["@I1@"]"""),
        };

        var digest = await Validate(WriteGed(), arguments);

        Assert.Equal(10, digest.GetProperty("earnedTotal").GetInt32());
        Assert.False(digest.TryGetProperty("earned", out _));
    }

    [Fact]
    public async Task APlan_ReportsEachEntrysOwnEarnedCards()
    {
        string ged = WriteGed();
        string note = WriteChangeset("""
            { "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateNote", "record": "@I3@", "purpose": "biography",
              "text": "Ruth taught school.", "citations": [{ "source": "@S1@", "page": "p. 4", "quay": 2 }] } ] } ] }
            """, "note.json");
        var plan = Json($$"""
            [ { "changesetPath": {{JsonSerializer.Serialize(WriteChangeset(AddPhilip))}}, "items": "all" },
              { "changesetPath": {{JsonSerializer.Serialize(note)}}, "items": "all" } ]
            """);

        var result = await Apply(ged, new ApplyChangesetArguments(null, null) { Plan = plan, Earned = Json("true") });

        var entries = result.GetProperty("plan").EnumerateArray().Select(e => e.GetProperty("result")).ToList();
        Assert.Equal([("new-child", "@I1@", 10)], Cards(entries[0]));
        Assert.Equal([("biography", "@I3@", 3)], Cards(entries[1]));
    }

    static string Entry(string changesetPath) => $$"""{ "changesetPath": {{JsonSerializer.Serialize(changesetPath)}}, "items": "all" }""";

    [Fact]
    public async Task APlan_EarnsWhatItsOperationsWouldEarnAsOneChangeset()
    {
        string ged = WriteGed();
        string note = WriteChangeset("""
            { "items": [ { "item": 1, "ops": [
              { "op": "createOrUpdateNote", "record": "@I3@", "purpose": "biography", "text": "Ruth taught school.",
                "citations": [{ "source": "@S1@", "page": "p. 4", "quay": 2 }] },
              { "op": "createOrUpdateChild", "family": "@F1@", "child": "@NewI2@" } ] , "people": [ { "xref": "@NewI2@", "name": "Hugh /Ash/", "sex": "M" } ] } ] }
            """, "note.json");
        string occupation = WriteChangeset("""
            { "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateVital", "record": "@I3@", "fact": "OCCU", "value": "Teacher",
              "citations": [{ "source": "@S1@", "page": "p. 5", "quay": 2 }] } ] } ] }
            """, "occupation.json");
        var plan = Json($"[ {Entry(note)}, {Entry(WriteChangeset(AddPhilip))}, {Entry(occupation)} ]");

        var result = await Apply(ged, new ApplyChangesetArguments(null, null) { Plan = plan, Earned = Json("true") });

        var entries = result.GetProperty("plan").EnumerateArray().Select(e => Cards(e.GetProperty("result"))).ToList();
        Assert.Equal([("new-child", "@I1@", 10), ("biography", "@I3@", 3)], entries[0]);
        Assert.Equal([("new-child", "@I1@", 10)], entries[1]);
        Assert.Empty(entries[2]);
    }

    [Theory]
    [InlineData(false, "scopeXrefs needs earned: true")]
    [InlineData(true, "give studySurnames or scopeXrefs, not both")]
    public async Task AScopeEarnedCannotUse_IsRefused(bool earned, string expected)
    {
        var arguments = new ValidateChangesetArguments(WriteChangeset(AddPhilip), "all")
        {
            Earned = earned ? Json("true") : default, ScopeXrefs = Json("""["@I1@"]"""), StudySurnames = earned ? Json("""["Ash"]""") : default,
        };

        var result = await new ValidateChangesetTool(WriteGed(), new ToolGate()).HandleAsync(arguments, CancellationToken.None);

        Assert.Contains(expected, ErrorText(result));
    }

    [Fact]
    public async Task ApplyWithStudySurnamesButNotEarned_IsRefused()
    {
        var arguments = new ApplyChangesetArguments(WriteChangeset(AddPhilip), "all") { StudySurnames = Json("""["Ash"]""") };

        var result = await new ApplyChangesetTool(WriteGed(), new ToolGate(), readOnly: false).HandleAsync(arguments, CancellationToken.None);

        Assert.Contains("studySurnames needs earned: true", ErrorText(result));
    }
}
