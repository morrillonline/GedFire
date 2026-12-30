namespace GedCore.Tests;

public class StructureOpsTests : ApplyTestBase
{
    private static readonly string[] Lines =
    [
        "0 HEAD", "1 GEDC", "2 VERS 7.0", "1 SCHMA", "2 TAG _NICK https://example.org/nick",
        "0 @I1@ INDI", "1 NAME Mercy /Ash/", "1 _NICK Merry", "2 CONT and bright", "1 FAMS @F1@",
        "0 @F1@ FAM", "1 WIFE @I1@",
        "0 @R1@ REPO", "1 NAME Old archive",
        "0 @S1@ SOUR", "1 TITL Town book", "1 REPO @R1@",
        "0 TRLR",
    ];

    private static string Changeset(params string[] ops) => $$"""{ "items": [ { "item": 1, "ops": [ {{string.Join(",", ops)}} ] } ] }""";

    private static string Write(string record, string path, string rest) =>
        $$"""{ "op": "createOrUpdateStructure", "record": "{{record}}", "path": [ {{path}} ], {{rest}} }""";

    private static string Delete(string record, string path) => $$"""{ "op": "deleteStructure", "record": "{{record}}", "path": [ {{path}} ] }""";

    [Theory]
    [InlineData("@R1@", """{ "tag": "BIRT" }""", "\"value\": \"\"", "GEDCOM 7 has no BIRT there")]
    [InlineData("@I1@", """{ "tag": "RESN" }""", "\"value\": \"SECRET\"", "RESN takes one of")]
    [InlineData("@I1@", """{ "tag": "ALIA" }""", "\"value\": \"@S1@\"", "points to a INDI record")]
    [InlineData("@I1@", """{ "tag": "FAMC" }""", "\"value\": \"@F1@\"", "family link")]
    [InlineData("@F1@", """{ "tag": "CHIL" }""", "\"value\": \"@I1@\"", "family link")]
    [InlineData("@I1@", """{ "tag": "CHAN" }""", "\"value\": \"\"", "stamped by apply")]
    [InlineData("HEAD", """{ "tag": "GEDC" }, { "tag": "VERS" }""", "\"value\": \"5.5\"", "file's version")]
    [InlineData("@R1@", """{ "tag": "NAME" }""", "\"value\": \"Second\", \"add\": true", "takes one NAME")]
    [InlineData("@I1@", """{ "tag": "ASSO" }""", "\"value\": \"@I1@\"", "requires ROLE")]
    [InlineData("@R1@", """{ "tag": "NOTE" }""", "\"value\": \"See @I1@.\"", "internal id")]
    public void AWriteGedcomDoesNotAllow_IsRefused_AndTheFileIsUntouched(string record, string path, string rest, string why)
    {
        WriteFile(Lines);

        var result = Run(Changeset(Write(record, path, rest)));

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains(why));
        Assert.Null(result.OutputBytes);
    }

    [Theory]
    [InlineData("@R1@", """{ "tag": "NAME" }""", "requires a NAME")]
    [InlineData("@R1@", "", "still point to it")]
    [InlineData("@I1@", "", "use deletePerson")]
    [InlineData("@I1@", """{ "tag": "FAMS" }""", "family link")]
    public void ADeleteThatWouldBreakTheFile_IsRefused(string record, string path, string why)
    {
        WriteFile(Lines);

        var result = Run(Changeset(Delete(record, path)));

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains(why));
    }

    [Fact]
    public void ARewrittenExtensionValue_KeepsNoOldContinuation()
    {
        WriteFile(Lines);

        RunExpectSuccess(Changeset(Write("@I1@", """{ "tag": "_NICK" }""", "\"value\": \"May\"")));

        Assert.Equal("May", ReadDoc().ByXref["@I1@"].FirstChild("_NICK")!.FullValue());
    }

    [Fact]
    public void ANewRecord_IsPointedToByALaterOp_AndASecondRunAddsNothing()
    {
        WriteFile(Lines);
        string changeset = Changeset(
            """{ "op": "createOrUpdateStructure", "record": "@NewR@", "recordType": "REPO", "substructures": [ { "tag": "NAME", "value": "State archive" } ] }""",
            Write("@NewR@", """{ "tag": "ADDR" }""", "\"value\": \"1 High Street\\nSalem\""),
            Write("@S1@", """{ "tag": "REPO" }""", "\"value\": \"@NewR@\""));

        RunExpectSuccess(changeset);
        var second = RunExpectSuccess(changeset);

        var doc = ReadDoc();
        var added = Assert.Single(doc.Records, r => r.Tag == "REPO" && r.Xref != "@R1@");
        Assert.Equal("1 High Street\nSalem", added.FirstChild("ADDR")!.FullValue());
        Assert.Equal(added.Xref, doc.ByXref["@S1@"].FirstChild("REPO")!.Value);
        Assert.Null(second.OutputBytes);
    }

    [Fact]
    public void ADeleteOfWhatIsNotThere_IsANoOp()
    {
        WriteFile(Lines);

        var result = RunExpectSuccess(Changeset(Delete("@I1@", """{ "tag": "RESN" }"""), Delete("@R9@", "")));

        Assert.Null(result.OutputBytes);
    }
}
