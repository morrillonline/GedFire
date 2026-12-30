namespace GedCore.Tests;

public class FieldRemovalTests : ApplyTestBase
{
    private static readonly string[] Cited =
    [
        "0 HEAD", "1 GEDC", "2 VERS 7.0",
        "0 @I1@ INDI", "1 NAME Mercy /Ash/",
        "1 BIRT", "2 DATE 1795", "2 PLAC Salem", "2 SOUR @S1@", "3 PAGE p. 1", "3 QUAY 1",
        "0 @S1@ SOUR", "1 TITL A source",
        "0 TRLR",
    ];

    private static string Item(string op) => $$"""{ "items": [ { "item": 1, "ops": [ {{op}} ] } ] }""";

    private static string Birth(string fields) =>
        Item($$"""{ "op": "createOrUpdateVital", "record": "@I1@", "fact": "BIRT", {{fields}} }""");

    private static string Citation(string fields) =>
        Item($$"""{ "op": "createOrUpdateCitation", "record": "@I1@", "fact": "BIRT", "citations": [ { "source": "@S1@", {{fields}} } ] }""");

    private GedRecord Held() => ReadDoc().ByXref["@I1@"].FirstChild("BIRT")!;

    [Fact]
    public void RemovingADate_KeepsTheRestOfTheFact()
    {
        WriteFile(Cited);

        var result = RunExpectSuccess(Birth("\"remove\": [\"date\"]"));

        Assert.Equal(["PLAC", "SOUR"], Held().Children.Select(c => c.Tag));
        Assert.Contains(result.Log, l => l.Contains("date '1795' removed"));
    }

    [Fact]
    public void RemovingADate_WithDrop_DropsItsCitations()
    {
        WriteFile(Cited);

        RunExpectSuccess(Birth("\"remove\": [\"date\"], \"replacedCitations\": \"drop\""));

        Assert.Equal(["PLAC"], Held().Children.Select(c => c.Tag));
    }

    [Fact]
    public void RemovingAFieldAlreadyGone_IsANoOp()
    {
        WriteFile(Cited);
        RunExpectSuccess(Birth("\"remove\": [\"place\"]"));
        byte[] afterFirst = ReadBytes();

        RunExpectSuccess(Birth("\"remove\": [\"place\"]"));

        Assert.Equal(afterFirst, ReadBytes());
    }

    [Theory]
    [InlineData("\"date\": \"1796\", \"remove\": [\"date\"]", "date is both given and removed")]
    [InlineData("\"mode\": \"add\", \"remove\": [\"date\"]", "nothing to remove")]
    [InlineData("\"remove\": [\"quay\"]", "must be")]
    public void AContradictoryRemoval_IsRefused(string fields, string reason)
    {
        WriteFile(Cited);

        var result = Run(() => Birth(fields));

        Assert.Contains(result, e => e.Contains(reason));
    }

    [Fact]
    public void RemovingFromACitationAlreadyWithoutThePage_IsANoOp()
    {
        WriteFile(Cited);
        RunExpectSuccess(Citation("\"page\": \"p. 1\", \"remove\": [\"page\"]"));
        byte[] afterFirst = ReadBytes();

        RunExpectSuccess(Citation("\"page\": \"p. 1\", \"remove\": [\"page\"]"));

        Assert.Equal(afterFirst, ReadBytes());
    }

    [Fact]
    public void RemovingFromACitationNotHeld_IsRefused()
    {
        WriteFile(Cited);

        var result = Run(() => Citation("\"page\": \"p. 7\", \"remove\": [\"quay\"]"));

        Assert.Contains(result, e => e.Contains("names no held citation"));
    }

    // The errors of a changeset, whether the contract or the applier refuses it.
    private IReadOnlyList<string> Run(Func<string> changeset)
    {
        var reading = GedCore.Apply.Changeset.Read(changeset());
        return reading.Changeset is null ? reading.Errors : Run(reading.Changeset).Errors;
    }
}
