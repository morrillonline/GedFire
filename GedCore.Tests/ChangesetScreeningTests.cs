using GedCore.Apply;
using GedCore.Ged70;

namespace GedCore.Tests;

public class ChangesetScreeningTests
{
    private static ScreenedChangeset Screen(string json) =>
        ChangesetScreening.Read(json, () => Ged70Parser.Parse("0 HEAD\n1 GEDC\n2 VERS 7.0\n0 @I1@ INDI\n1 NAME Mercy /Ash/\n0 TRLR\n"));

    [Fact]
    public void ASoundChangeset_IsReadWhole()
    {
        var screened = Screen("""{ "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateNote", "record": "@I1@", "text": "A." } ] } ] }""");

        Assert.Empty(screened.Errors);
        Assert.Single(screened.Changeset!.Items);
    }

    [Fact]
    public void APersonOnlyAFaultyOpNames_DoesNotHideTheOtherOps()
    {
        var screened = Screen("""
            { "items": [ { "item": 1, "people": [ { "xref": "@NewLevi@", "name": "Levi /Ash/" } ], "ops": [
              { "op": "createOrUpdateSpouse", "person": "@I1@", "spouse": "@NewLevi@", "family": "@NewFam@", "colour": "red" },
              { "op": "createOrUpdateNote", "record": "@I1@", "text": "A." } ] } ] }
            """);

        Assert.Single(Assert.Single(screened.Changeset!.Items).Ops);
    }

    [Theory]
    [InlineData("""{ "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateNote", "record": "@I1@", "text": "A." } ] } ], "colour": "red" }""")]
    [InlineData("not json")]
    public void AFaultOutsideAnyOp_LeavesNothingToRun(string json)
    {
        var screened = Screen(json);

        Assert.Null(screened.Changeset);
        Assert.NotEmpty(screened.Errors);
    }
}
