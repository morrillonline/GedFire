namespace GedCore.Tests;

/// <summary>The fact ops write and remove facts of people and families only, never links or other records.</summary>
public class FactOpTargetTests : ApplyTestBase
{
    [Theory]
    [InlineData("FAMS")]
    [InlineData("FAMC")]
    [InlineData("SOUR")]
    [InlineData("NOTE")]
    [InlineData("OBJE")]
    public void DeleteVital_OfATagThatIsNotAFact_IsRefused(string tag) =>
        AssertRefused($$"""{ "op": "deleteVital", "record": "@I00001@", "fact": "{{tag}}" }""", "is not a fact tag");

    [Theory]
    [InlineData("HUSB")]
    [InlineData("CHIL")]
    public void CreateOrUpdateVital_OfALinkTag_IsRefused(string tag) =>
        AssertRefused($$"""{ "op": "createOrUpdateVital", "record": "@F00001@", "fact": "{{tag}}", "value": "x" }""", "is not a fact tag");

    [Theory]
    [InlineData("""{ "op": "createOrUpdateVital", "record": "@S00001@", "fact": "RESI", "value": "x" }""")]
    [InlineData("""{ "op": "deleteVital", "record": "@S00001@", "fact": "TITL" }""")]
    public void AFactOp_OnARecordThatIsNotAPersonOrFamily_IsRefused(string op) => AssertRefused(op, "is not a person or family");

    [Fact]
    public void AnExtensionTag_IsAFact()
    {
        WriteBaseFile();

        RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "createOrUpdateVital", "record": "@I00001@", "fact": "_MILT", "value": "x" } ] } ] }
            """);

        Assert.NotNull(ReadDoc().ByXref["@I00001@"].FirstChild("_MILT"));
    }

    [Fact]
    public void ANewPersonsFact_ThatIsNotAFactTag_IsRefused()
    {
        WriteBaseFile();

        var result = Run("""
            { "items": [ { "item": 1,
              "people": [ { "xref": "@NewI1@", "name": "Junior /Test/", "facts": [ { "fact": "FAMS", "value": "@F00001@" } ] } ],
              "ops": [ { "op": "createOrUpdateChild", "family": "@F00001@", "child": "@NewI1@" } ] } ] }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("FAMS is not a fact tag"));
    }

    [Fact]
    public void AMergeResolution_ThatWritesATagThatIsNotAFact_IsRefused() =>
        AssertRefused("""
            { "op": "mergePerson", "survivor": "@I00002@", "duplicate": "@I00003@",
              "facts": [ { "fact": "FAMS", "value": "x" } ] }
            """, "FAMS is not a fact tag");

    void AssertRefused(string op, string message)
    {
        WriteBaseFile();

        var result = Run($$"""{ "items": [ { "item": 1, "ops": [ {{op}} ] } ] }""");

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains(message));
    }
}
