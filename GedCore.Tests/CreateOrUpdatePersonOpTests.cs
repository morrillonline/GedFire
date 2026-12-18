using GedCore.Apply;

namespace GedCore.Tests;

public class CreateOrUpdatePersonOpTests : ApplyTestBase
{
    static readonly string[] EmptyTree = ["0 HEAD", "1 GEDC", "2 VERS 7.0", "0 TRLR"];

    const string FirstPerson = """
        {
          "newSources": [ { "xref": "@NewS1@", "ops": [
            { "op": "createOrUpdateSource", "xref": "@NewS1@", "title": "Statement of the tree's owner" } ] } ],
          "items": [ { "item": 1,
            "people": [ { "xref": "@NewI1@", "name": "Sarah Jane /Ashby/", "sex": "F" } ],
            "ops": [
              { "op": "createOrUpdatePerson", "person": "@NewI1@" },
              { "op": "createOrUpdateVital", "record": "@NewI1@", "fact": "BIRT", "date": "1802",
                "citations": [ { "source": "@NewS1@", "quay": 2 } ] } ] } ]
        }
        """;

    [Fact]
    public void AddsTheFirstPersonOfAnEmptyTree_WithTheFactsLaterOpsWrite()
    {
        WriteFile(EmptyTree);

        var result = RunExpectSuccess(FirstPerson);

        var person = ReadDoc().ByXref[result.MintedXrefs["@NewI1@"]];
        Assert.Equal("Sarah Jane /Ashby/", person.FirstChild("NAME")!.Value);
        Assert.Equal("F", person.FirstChild("SEX")!.Value);
        var birth = person.FirstChild("BIRT")!;
        Assert.Equal("1802", birth.FirstChild("DATE")!.Value);
        Assert.Equal(result.MintedXrefs["@NewS1@"], birth.FirstChild("SOUR")!.Value);
    }

    [Fact]
    public void RefusesANewPerson_WhenTheTreeAlreadyHoldsOne()
    {
        WriteBaseFile();

        var result = Run(FirstPerson);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("the tree already holds a person"));
    }

    [Fact]
    public void RefusesASecondUnlinkedPerson_InTheSameChangeset()
    {
        WriteFile(EmptyTree);

        var result = Run("""
            { "items": [ { "item": 1,
                "people": [ { "xref": "@NewI1@", "name": "Sarah /Ashby/" }, { "xref": "@NewI2@", "name": "Ruth /Ashby/" } ],
                "ops": [
                  { "op": "createOrUpdatePerson", "person": "@NewI1@" },
                  { "op": "createOrUpdatePerson", "person": "@NewI2@" } ] } ] }
            """);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.StartsWith("createOrUpdatePerson @NewI2@: the tree already holds a person"));
    }

    [Fact]
    public void LetsLaterOpsLinkRelativesToTheFirstPerson()
    {
        WriteFile(EmptyTree);

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1,
                "people": [ { "xref": "@NewI1@", "name": "Sarah /Ashby/", "sex": "F" }, { "xref": "@NewI2@", "name": "John /Ashby/", "sex": "M" } ],
                "ops": [
                  { "op": "createOrUpdatePerson", "person": "@NewI1@" },
                  { "op": "createOrUpdateParent", "person": "@NewI1@", "role": "father", "parent": "@NewI2@", "family": "@NewF1@" } ] } ] }
            """);

        var family = ReadDoc().ByXref[result.MintedXrefs["@NewF1@"]];
        Assert.Equal(result.MintedXrefs["@NewI2@"], family.FirstChild("HUSB")!.Value);
        Assert.Equal(result.MintedXrefs["@NewI1@"], family.FirstChild("CHIL")!.Value);
    }

    [Fact]
    public void AnExistingPersonIsANoOp()
    {
        WriteBaseFile();
        byte[] before = ReadBytes();

        var result = RunExpectSuccess("""
            { "items": [ { "item": 1, "ops": [ { "op": "createOrUpdatePerson", "person": "@I00001@" } ] } ] }
            """);

        Assert.Null(result.OutputBytes);
        Assert.Equal(before, ReadBytes());
    }
}
