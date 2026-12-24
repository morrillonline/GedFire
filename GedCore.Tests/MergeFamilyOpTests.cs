namespace GedCore.Tests;

/// <summary>mergeFamily: two FAM records of one couple become one.</summary>
public class MergeFamilyOpTests : ApplyTestBase
{
    static string[] Couple(string secondMarriageDate = "1850", string secondHusband = "@I1@") =>
    [
        "0 HEAD", "1 GEDC", "2 VERS 7.0",
        "0 @I1@ INDI", "1 NAME Hiram /Test/", "1 SEX M", "1 FAMS @F1@", "1 FAMS @F2@",
        "0 @I2@ INDI", "1 NAME Ada /Vale/", "1 SEX F", "1 FAMS @F1@", "1 FAMS @F2@",
        "0 @I3@ INDI", "1 NAME Ben /Test/", "1 FAMC @F2@",
        "0 @I4@ INDI", "1 NAME Hiram /Test/", "1 SEX M",
        "0 @F1@ FAM", "1 HUSB @I1@", "1 WIFE @I2@", "1 MARR", "2 DATE 1850", "2 SOUR @S1@", "3 PAGE 1",
        "0 @F2@ FAM", $"1 HUSB {secondHusband}", "1 WIFE @I2@", "1 CHIL @I3@",
        "1 MARR", $"2 DATE {secondMarriageDate}", "2 SOUR @S1@", "3 PAGE 2", "1 SOUR @S1@", "2 PAGE 3",
        "0 @S1@ SOUR", "1 TITL Register",
        "0 TRLR",
    ];

    const string Merge = """{ "items": [ { "item": 1, "ops": [ { "op": "mergeFamily", "survivor": "@F1@", "duplicate": "@F2@" } ] } ] }""";

    [Fact]
    public void TheSurvivor_HoldsBothRecordsChildrenAndCitations_AndNoNote()
    {
        WriteFile(Couple());

        var result = RunExpectSuccess(Merge);

        var doc = ReadDoc();
        var family = doc.ByXref["@F1@"];
        Assert.False(doc.ByXref.ContainsKey("@F2@"));
        Assert.Equal("@I3@", Assert.Single(family.ChildrenByTag("CHIL")).Value);
        Assert.Equal(["1", "2"], family.FirstChild("MARR")!.ChildrenByTag("SOUR").Select(s => s.FirstChild("PAGE")!.Value));
        Assert.Equal("3", family.FirstChild("SOUR")!.FirstChild("PAGE")!.Value);
        Assert.Empty(family.ChildrenByTag("NOTE"));
        Assert.Equal("@F1@", Assert.Single(doc.ByXref["@I1@"].ChildrenByTag("FAMS")).Value);
        Assert.Equal("@F1@", doc.ByXref["@I3@"].FirstChild("FAMC")!.Value);
        Assert.Empty(result.Changes.Families["@F1@"].AddedChildren);
        Assert.Empty(result.Changes.Families["@F1@"].AddedPartners);
        Assert.Empty(result.Changes.Facts);
    }

    [Fact]
    public void MarriagesThatDiffer_MustBeResolved()
    {
        WriteFile(Couple(secondMarriageDate: "1851"));

        var refused = Run(Merge);
        var resolved = Run("""
            { "items": [ { "item": 1, "ops": [ { "op": "mergeFamily", "survivor": "@F1@", "duplicate": "@F2@",
              "facts": [ { "fact": "MARR", "keep": "survivor" } ] } ] } ] }
            """);

        Assert.Contains(refused.Errors, e => e.Contains("MARR differs on both records"));
        Assert.True(resolved.Success, string.Join("; ", resolved.Errors));
    }

    [Theory]
    [InlineData("survivor")]
    [InlineData("duplicate")]
    public void AResolutionBetweenEqualStatements_KeepsBothCitations(string keep)
    {
        WriteFile(Couple());

        RunExpectSuccess(Merge.Replace("} ] } ] }", $", \"facts\": [ {{ \"fact\": \"MARR\", \"keep\": \"{keep}\" }} ] }} ] }} ] }}"));

        var marriage = ReadDoc().ByXref["@F1@"].FirstChild("MARR")!;
        Assert.Equal(["1", "2"], marriage.ChildrenByTag("SOUR").Select(s => s.FirstChild("PAGE")!.Value).Order());
    }

    [Fact]
    public void DifferentPartners_AreRefused_UntilThePeopleAreMergedFirst()
    {
        WriteFile(Couple(secondHusband: "@I4@"));

        var refused = Run(Merge);
        var merged = Run("""
            { "items": [ { "item": 1, "ops": [
              { "op": "mergePerson", "survivor": "@I1@", "duplicate": "@I4@" },
              { "op": "mergeFamily", "survivor": "@F1@", "duplicate": "@F2@" } ] } ] }
            """);

        Assert.Contains(refused.Errors, e => e.Contains("different HUSB partners"));
        Assert.True(merged.Success, string.Join("; ", merged.Errors));
    }
}
