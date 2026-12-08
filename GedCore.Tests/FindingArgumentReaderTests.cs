using System.Text.Json;
using GedCore.Drafting;

namespace GedCore.Tests;

public class FindingArgumentReaderTests
{
    const string Full = """
        { "anchors": ["Born in Salem in 1850.", { "class": "A1", "text": "The record names Ann as wife; Ann is Ann Blake (@I2@).", "finding": "F-3" }],
          "identity": "Searched for Harry Morrill born 1850: three candidates, the runner-up @I9@ at 0.41.",
          "exclusions": [
            { "name": "Harry Morrill", "xref": "@I9@", "fact": "a death in 1801", "finding": "F-2" },
            { "xref": "@I8@", "contradiction": { "field": "birthYear", "record": "1851", "tree": "1867" } } ],
          "cautions": "The census gives 1851.",
          "difficulty": "medium" }
        """;

    static (System.Text.Json.Nodes.JsonObject? Argument, List<string> Errors) Read(string json)
    {
        var errors = new List<string>();
        var argument = FindingArgumentReader.Read(JsonDocument.Parse(json).RootElement, "argument", errors);
        return (argument, errors);
    }

    [Fact]
    public void AValidArgument_IsReturnedExactlyAsGiven()
    {
        var (argument, errors) = Read(Full);

        Assert.Empty(errors);
        Assert.True(JsonElement.DeepEquals(JsonDocument.Parse(Full).RootElement, JsonDocument.Parse(argument!.ToJsonString()).RootElement));
    }

    [Theory]
    [InlineData("""{ "anchors": ["A4 Same name in the same town."], "identity": "One match." }""")]
    [InlineData("""{ "anchors": ["x"], "identity": "One match.", "difficulty": "HIGH", "cautions": null }""")]
    [InlineData("""{ "anchors": ["x"], "identity": "One match.", "exclusions": [ { "name": "Ann", "xref": "@I9@", "fact": "a death in 1801" } ] }""")]
    public void AnArgumentWithAnAnchorAndASurvey_IsValid_WithStringAnchorsAsBefore(string json)
    {
        var (argument, errors) = Read(json);

        Assert.Empty(errors);
        Assert.NotNull(argument);
    }

    [Theory]
    [InlineData("""{ "identity": "One match." }""", "argument.anchors must list at least one anchor")]
    [InlineData("""{ "anchors": [], "identity": "One match." }""", "argument.anchors must list at least one anchor")]
    [InlineData("""{ "anchors": ["x"] }""", "argument.identity must say how the identity was resolved")]
    [InlineData("""{ "anchors": ["x"], "identity": "  " }""", "argument.identity must say how the identity was resolved")]
    [InlineData("""{ "anchors": ["x"], "identity": "y", "exclusions": [ { "xref": "@I9@", "name": "Ann" } ] }""", "argument.exclusions[0] needs a contradiction or a fact")]
    [InlineData("""{ "anchors": ["x"], "identity": "y", "exclusions": [ { "name": "Ann", "fact": "died 1801" } ] }""", "argument.exclusions[0].xref is required.")]
    [InlineData("""{ "anchors": ["x"], "identity": "y", "exclusions": [ { "xref": "I9", "fact": "died 1801" } ] }""", "argument.exclusions[0].xref must be an xref such as \"@I9@\".")]
    [InlineData("""{ "anchors": ["x"], "identity": "y", "difficulty": "easy" }""", "argument.difficulty must be one of low, medium, high.")]
    public void AnArgumentMissingWhatItMustSay_IsRefusedNamingTheField(string json, string expected)
    {
        var (argument, errors) = Read(json);

        Assert.Null(argument);
        Assert.Contains(expected, Assert.Single(errors));
    }

    [Theory]
    [InlineData("""{ "class": "A5", "text": "x" }""", "argument.anchors[0].class must be one of A1, A2, A3, A4.")]
    [InlineData("""{ "class": "a1", "text": "x" }""", "argument.anchors[0].class must be one of A1, A2, A3, A4.")]
    [InlineData("""{ "text": "x" }""", "argument.anchors[0].class is required.")]
    [InlineData("""{ "class": "A1", "text": "" }""", "argument.anchors[0].text must not be empty.")]
    [InlineData("""{ "class": "A1", "text": "two\nlines" }""", "argument.anchors[0].text must be one line, with no line break.")]
    [InlineData("""{ "class": "A1", "text": "x", "why": "y" }""", "argument.anchors[0].why is not a recognized field")]
    [InlineData("1", "argument.anchors[0] must be an object.")]
    public void AnObjectAnchor_IsCheckedField_ByField(string anchor, string expected) =>
        Assert.Contains(expected, Assert.Single(Read($$"""{ "anchors": [{{anchor}}], "identity": "y" }""").Errors));

    [Theory]
    [InlineData("""{ "field": "height", "record": "1", "tree": "2" }""", "contradiction.field must be one of sex, birthYear")]
    [InlineData("""{ "field": "birthYear", "record": "1851" }""", "contradiction.tree is required.")]
    [InlineData("""{ "field": "birthYear", "record": "1851", "tree": "1867", "note": "x" }""", "contradiction.note is not a recognized field")]
    public void AContradiction_HasMatchRecordsShape(string contradiction, string expected) =>
        Assert.Contains(expected, Assert.Single(Read($$"""{ "anchors": ["x"], "identity": "y", "exclusions": [ { "xref": "@I9@", "contradiction": {{contradiction}} } ] }""").Errors));

    [Theory]
    [InlineData("recordPerson")]
    [InlineData("recordDeathYear")]
    [InlineData("aliveAfter")]
    [InlineData("minAge")]
    [InlineData("estimatedBirth")]
    public void EveryFieldMatchRecordReports_IsAccepted(string field) =>
        Assert.Empty(Read($$"""{ "anchors": ["x"], "identity": "y", "exclusions": [ { "xref": "@I9@", "contradiction": { "field": "{{field}}", "record": "1718", "tree": "DEAT 1788" } } ] }""").Errors);

    [Theory]
    [InlineData("""{ "anchors": "one", "identity": "y" }""", "argument.anchors must be an array.")]
    [InlineData("""{ "anchors": ["x"], "identity": "y", "cautions": ["a"] }""", "argument.cautions must be a string.")]
    [InlineData("""{ "anchors": ["x"], "identity": "y", "exclusions": [ "Ann" ] }""", "argument.exclusions[0] must be an object.")]
    [InlineData("""{ "anchors": ["x"], "identity": "y", "mood": "x" }""", "argument.mood is not a recognized field")]
    public void AWrongShape_IsRejectedNamingTheField(string json, string expected)
    {
        var (argument, errors) = Read(json);

        Assert.Null(argument);
        Assert.Contains(expected, Assert.Single(errors));
    }

    [Fact]
    public void ANonObject_IsRejected() =>
        Assert.Contains("argument must be an object", Assert.Single(Read("[]").Errors));
}
