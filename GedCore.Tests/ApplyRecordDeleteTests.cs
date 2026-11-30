namespace GedCore.Tests;

/// <summary>deletePerson and deleteFamily: the record goes, every pointer to it goes, and no other record is lost.</summary>
public class ApplyRecordDeleteTests : ApplyTestBase
{
    [Fact]
    public void DeletePerson_RemovesTheRecordAndEveryLinkToIt()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deletePerson", "person": "@I00004@" } ] } ] }
            """);

        var doc = ReadDoc();
        Assert.False(doc.ByXref.ContainsKey("@I00004@"));
        Assert.Equal(-1, result.Deltas["INDI"]);
        Assert.Empty(doc.ByXref["@F00002@"].ChildrenByTag("WIFE"));
        Assert.Empty(doc.ByXref["@F00003@"].ChildrenByTag("WIFE"));
        Assert.Equal("@I00001@", doc.ByXref["@F00002@"].FirstChild("HUSB")!.Value);
    }

    [Fact]
    public void DeletePerson_DeletesAFamilyLeftWithNoMembers_AndItsBackLinks()
    {
        WriteBaseFile();

        RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deletePerson", "person": "@I00001@" },
              { "op": "deletePerson", "person": "@I00002@" },
              { "op": "deletePerson", "person": "@I00003@" } ] } ] }
            """);

        var doc = ReadDoc();
        Assert.False(doc.ByXref.ContainsKey("@F00001@"));
        Assert.DoesNotContain(doc.ByXref["@I00004@"].ChildrenByTag("FAMS"), l => l.Value == "@F00001@");
    }

    [Fact]
    public void DeletePerson_Absent_IsNoOp()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deletePerson", "person": "@I09999@" } ] } ] }
            """);

        Assert.Contains(result.Log, l => l.Contains("@I09999@: no-op (absent)"));
    }

    [Fact]
    public void DeletePerson_NamingAFamily_FailsValidation()
    {
        WriteBaseFile();

        var result = Run("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deletePerson", "person": "@F00001@" } ] } ] }
            """, dryRun: true);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("@F00001@: not an INDI record"));
    }

    [Fact]
    public void DeleteFamily_RemovesTheRecordAndBackLinks_AndKeepsTheMembers()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deleteFamily", "family": "@F00002@" } ] } ] }
            """);

        var doc = ReadDoc();
        Assert.False(doc.ByXref.ContainsKey("@F00002@"));
        Assert.Equal(-1, result.Deltas["FAM"]);
        Assert.DoesNotContain(doc.ByXref["@I00001@"].ChildrenByTag("FAMS"), l => l.Value == "@F00002@");
        Assert.Contains(doc.ByXref["@I00001@"].ChildrenByTag("FAMS"), l => l.Value == "@F00003@");
        Assert.True(doc.ByXref.ContainsKey("@I00004@"));
    }

    [Fact]
    public void DeleteFamily_Absent_IsNoOp()
    {
        WriteBaseFile();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [
              { "op": "deleteFamily", "family": "@F09999@" } ] } ] }
            """);

        Assert.Contains(result.Log, l => l.Contains("@F09999@: no-op (absent)"));
    }
}
