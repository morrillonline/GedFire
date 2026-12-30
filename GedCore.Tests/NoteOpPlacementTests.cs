namespace GedCore.Tests;

/// <summary>createOrUpdateNote on a note under a fact, and on a shared note.</summary>
public class NoteOpPlacementTests : ApplyTestBase
{
    private static readonly string[] Lines =
    [
        "0 HEAD", "1 GEDC", "2 VERS 7.0",
        "0 @I1@ INDI", "1 NAME Mercy /Ash/", "1 RESI", "2 DATE 1810", "1 RESI", "2 DATE 1820", "1 SNOTE @N1@",
        "0 @I2@ INDI", "1 NAME Aaron /Ash/", "1 SNOTE @N1@",
        "0 @N1@ SNOTE Shared note.",
        "0 TRLR",
    ];

    private static string Note(string fields) =>
        $$"""{ "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateNote", "record": "@I1@", {{fields}} } ] } ] }""";

    private const string Correction = "\"text\": \"Corrected.\", \"note\": \"Shared note.\"";

    [Fact]
    public void ANoteUnderOneOfSeveralFacts_NeedsAMatch()
    {
        WriteFile(Lines);

        var result = Run(Note("\"text\": \"At the mill.\", \"fact\": \"RESI\""));

        Assert.Contains(result.Errors, e => e.Contains("refine \"match\""));
    }

    [Fact]
    public void ANote_GoesUnderTheMatchedFact()
    {
        WriteFile(Lines);

        RunExpectSuccess(Note("\"text\": \"At the mill.\", \"fact\": \"RESI\", \"match\": { \"date\": \"1820\" }"));

        var note = ReadDoc().ByXref["@I1@"].ChildrenByTag("RESI").Last().FirstChild("NOTE")!;
        Assert.Equal(("At the mill.", 2), (note.Value, note.Level));
    }

    [Fact]
    public void ASharedNoteHeldTwice_IsNotChangedForBothByDefault()
    {
        WriteFile(Lines);

        var result = Run(Note(Correction));

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("allRecords"));
    }

    [Fact]
    public void ASharedNote_IsRewrittenForEveryRecord()
    {
        WriteFile(Lines);

        RunExpectSuccess(Note(Correction + ", \"allRecords\": true"));

        Assert.Equal("Corrected.", ReadDoc().ByXref["@N1@"].FullValue());
    }

    [Fact]
    public void RestatingASharedNote_IsANoOp()
    {
        byte[] original = WriteFile(Lines);

        RunExpectSuccess(Note("\"text\": \"Shared note.\""));

        Assert.Equal(original, ReadBytes());
    }
}
