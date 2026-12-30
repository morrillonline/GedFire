namespace GedCore.Tests;

public class ApplyRefusalsTests : ApplyTestBase
{
    private static readonly string[] Lines =
    [
        "0 HEAD", "1 GEDC", "2 VERS 7.0",
        "0 @I1@ INDI", "1 NAME Mercy /Ash/", "1 OCCU weaver",
        "0 @R1@ REPO", "1 NAME Old archive",
        "0 TRLR",
    ];

    [Fact]
    public void EveryRefusal_WhetherFoundBeforeOrWhileApplying_IsReportedInOneRun()
    {
        WriteFile(Lines);

        var result = Run("""
            { "items": [
              { "item": 1, "ops": [
                { "op": "createOrUpdateVital", "record": "@I9@", "fact": "OCCU", "value": "miller" },
                { "op": "createOrUpdateStructure", "record": "@R1@", "path": [ { "tag": "BIRT" } ], "value": "x" },
                { "op": "createOrUpdateStructure", "record": "@I1@", "path": [ { "tag": "RESN" } ], "value": "SECRET" } ] },
              { "item": 2, "ops": [
                { "op": "deleteStructure", "record": "@R1@", "path": [ { "tag": "NAME" } ] } ] } ] }
            """);

        Assert.False(result.Success);
        Assert.Null(result.OutputBytes);
        Assert.Contains(result.Errors, e => e.Contains("@I9@"));
        Assert.Contains(result.Errors, e => e.Contains("GEDCOM 7 has no BIRT there"));
        Assert.Contains(result.Errors, e => e.Contains("RESN takes one of"));
        Assert.Contains(result.Errors, e => e.Contains("requires a NAME"));
    }
}
