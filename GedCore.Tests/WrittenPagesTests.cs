namespace GedCore.Tests;

/// <summary>A run refuses the pages it writes that repeat their source, and no page it found.</summary>
public class WrittenPagesTests : ApplyTestBase
{
    void Seed() => WriteFile(
    [
        "0 HEAD", "1 GEDC", "2 VERS 7.0",
        "0 @I1@ INDI", "1 NAME Ada /Vale/", "1 BIRT", "2 DATE 1800", "2 SOUR @S1@", "3 PAGE Town Register of Vale, p. 1",
        "0 @S1@ SOUR", "1 TITL Town Register of Vale",
        "0 TRLR",
    ]);

    static string Cite(string page, int quay) => $$"""
        { "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateCitation", "record": "@I1@", "fact": "BIRT",
          "citations": [ { "source": "@S1@", "page": "{{page}}", "quay": {{quay}} } ] } ] } ] }
        """;

    [Fact]
    public void ANewPageNamingItsSource_IsRefused()
    {
        Seed();

        var result = Run(Cite("Town Register of Vale, p. 2", 2));

        Assert.Contains(result.Errors, e => e.Contains("contains the source's title"));
    }

    [Fact]
    public void RegradingAHeldPage_IsAllowed()
    {
        Seed();

        RunExpectSuccess(Cite("Town Register of Vale, p. 1", 2));
    }
}
