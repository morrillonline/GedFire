using System.Text;
using GedCore.Apply;
using GedCore.Ged70;

namespace GedCore.Tests;

/// <summary>
/// createOrUpdateNote and deleteNote: where a note stands among the record's notes ("after", a rewrite in place), and the
/// sources a dropped or deleted note's citations leave cited nowhere ("deleteUncitedSources").
/// </summary>
public class NoteOpsTests
{
    const string Document = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Nathaniel /Ash/
        1 NOTE First paragraph.
        2 SOUR @S1@
        3 PAGE p. 1
        1 NOTE Second paragraph.
        2 SOUR @S2@
        3 PAGE p. 2
        1 NOTE Third paragraph.
        2 SOUR @S2@
        3 PAGE p. 9
        0 @S1@ SOUR
        1 TITL Mills of the Valley
        0 @S2@ SOUR
        1 TITL Town Register
        0 @S3@ SOUR
        1 TITL Family Bible
        0 TRLR
        """;

    static ApplyResult Run(string ops) =>
        ChangesetApplier.Run(Encoding.UTF8.GetBytes(Document), Changeset.Parse($$"""{ "items": [ { "item": 1, "ops": [ {{ops}} ] } ] }"""), [1], dryRun: false);

    static GedDocument Applied(string ops)
    {
        var result = Run(ops);
        Assert.True(result.Success, string.Join("; ", result.Errors));
        return Ged70Parser.Read(new MemoryStream(result.OutputBytes!));
    }

    static string[] Notes(GedDocument doc) => [.. doc.ByXref["@I1@"].ChildrenByTag("NOTE").Select(n => n.FullValue())];

    [Fact]
    public void After_PlacesANewNoteDirectlyAfterTheNamedNote()
    {
        var doc = Applied("""{ "op": "createOrUpdateNote", "record": "@I1@", "text": "Inserted.", "after": "First paragraph." }""");

        Assert.Equal(["First paragraph.", "Inserted.", "Second paragraph.", "Third paragraph."], Notes(doc));
    }

    [Fact]
    public void After_MayNameANoteAnEarlierOpWrites()
    {
        var doc = Applied("""
            { "op": "createOrUpdateNote", "record": "@I1@", "text": "A." },
            { "op": "createOrUpdateNote", "record": "@I1@", "text": "B.", "after": "A." }
            """);

        Assert.Equal(["First paragraph.", "Second paragraph.", "Third paragraph.", "A.", "B."], Notes(doc));
    }

    [Fact]
    public void After_NamingNoNote_IsRefused()
    {
        var result = Run("""{ "op": "createOrUpdateNote", "record": "@I1@", "text": "A.", "after": "Fourth paragraph." }""");

        Assert.False(result.Success);
        Assert.Equal("createOrUpdateNote on @I1@: no note matches \"after\", on the record or written by an earlier op", Assert.Single(result.Errors));
    }

    [Fact]
    public void ARewriteToItsOwnText_StillDropsTheCitationsItDoesNotRestate_AndIsANoOpTheSecondTime()
    {
        const string op = """
            { "op": "createOrUpdateNote", "record": "@I1@", "text": "First paragraph.", "note": "First paragraph.",
              "replacedCitations": "drop", "citations": [ { "source": "@S3@", "page": "flyleaf" } ] }
            """;
        var once = Run(op);
        Assert.True(once.Success, string.Join("; ", once.Errors));

        var first = Ged70Parser.Read(new MemoryStream(once.OutputBytes!)).ByXref["@I1@"].ChildrenByTag("NOTE").First();
        Assert.Equal(["@S3@"], first.ChildrenByTag("SOUR").Select(s => s.Value));
        var again = ChangesetApplier.Run(once.OutputBytes!, Changeset.Parse($$"""{ "items": [ { "item": 1, "ops": [ {{op}} ] } ] }"""), [1], dryRun: false);
        Assert.True(again.Success, string.Join("; ", again.Errors));
        Assert.Null(again.OutputBytes);
    }

    [Fact]
    public void ARewrittenNote_KeepsItsPlace_UnlessAfterMovesIt()
    {
        var kept = Applied("""{ "op": "createOrUpdateNote", "record": "@I1@", "text": "Second, rewritten.", "note": "Second paragraph." }""");
        var moved = Applied("""
            { "op": "createOrUpdateNote", "record": "@I1@", "text": "Second, rewritten.", "note": "Second paragraph.", "after": "Third paragraph." }
            """);

        Assert.Equal(["First paragraph.", "Second, rewritten.", "Third paragraph."], Notes(kept));
        Assert.Equal(["First paragraph.", "Third paragraph.", "Second, rewritten."], Notes(moved));
    }

    [Fact]
    public void DeleteUncitedSources_DeletesOnlyTheSourcesTheNoteWasTheLastToCite()
    {
        var doc = Applied("""{ "op": "deleteNote", "record": "@I1@", "note": "First paragraph.", "deleteUncitedSources": true }""");

        Assert.Equal(["Second paragraph.", "Third paragraph."], Notes(doc));
        Assert.False(doc.ByXref.ContainsKey("@S1@"));
        Assert.True(doc.ByXref.ContainsKey("@S3@"));
    }

    [Fact]
    public void ASourceDroppedByOneOpAndCitedByALaterOne_IsKept()
    {
        var doc = Applied("""
            { "op": "deleteNote", "record": "@I1@", "note": "First paragraph.", "deleteUncitedSources": true },
            { "op": "createOrUpdateNote", "record": "@I1@", "text": "Fourth paragraph.", "citations": [ { "source": "@S1@", "page": "p. 4" } ] }
            """);

        Assert.True(doc.ByXref.ContainsKey("@S1@"));
        Assert.Equal(["@S1@"], doc.ByXref["@I1@"].ChildrenByTag("NOTE").Last().ChildrenByTag("SOUR").Select(s => s.Value));
    }

    [Fact]
    public void WithoutDeleteUncitedSources_ASourceLeftUncitedStays()
    {
        var doc = Applied("""{ "op": "deleteNote", "record": "@I1@", "note": "First paragraph." }""");

        Assert.True(doc.ByXref.ContainsKey("@S1@"));
    }

    [Fact]
    public void ARewriteDroppingItsCitations_DeletesASourceLeftUncited_AndKeepsOneStillCited()
    {
        var doc = Applied("""
            { "op": "createOrUpdateNote", "record": "@I1@", "text": "First, rewritten.", "note": "First paragraph.",
              "replacedCitations": "drop", "deleteUncitedSources": true, "citations": [ { "source": "@S3@", "page": "flyleaf" } ] },
            { "op": "createOrUpdateNote", "record": "@I1@", "text": "Second, rewritten.", "note": "Second paragraph.",
              "replacedCitations": "drop", "deleteUncitedSources": true, "citations": [ { "source": "@S3@", "page": "flyleaf" } ] }
            """);

        var first = doc.ByXref["@I1@"].ChildrenByTag("NOTE").First();
        Assert.Equal(["@S3@"], first.ChildrenByTag("SOUR").Select(s => s.Value));
        Assert.False(doc.ByXref.ContainsKey("@S1@"));
        Assert.True(doc.ByXref.ContainsKey("@S2@"));
    }

    // ---- a note under a fact, and a shared note ----

    const string NameAndSharedNotes = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Nathaniel /Ash/
        2 SOUR @S2@
        3 PAGE p. 3
        2 NOTE He was called Nat.
        3 SOUR @S1@
        4 PAGE p. 1
        2 NOTE He signed with a mark.
        1 NOTE He was called Nat.
        1 SNOTE @N1@
        0 @I2@ INDI
        1 NAME Mercy /Ash/
        1 SNOTE @N1@
        0 @N1@ SNOTE The Ash family kept the mill.
        1 SOUR @S3@
        0 @S1@ SOUR
        1 TITL Mills of the Valley
        0 @S2@ SOUR
        1 TITL Town Register
        0 @S3@ SOUR
        1 TITL Family Bible
        0 TRLR
        """;

    static ApplyResult RunOn(string document, string ops) =>
        ChangesetApplier.Run(Encoding.UTF8.GetBytes(document), Changeset.Parse($$"""{ "items": [ { "item": 1, "ops": [ {{ops}} ] } ] }"""), [1], dryRun: false);

    static GedDocument AppliedTo(string document, string ops)
    {
        var result = RunOn(document, ops);
        Assert.True(result.Success, string.Join("; ", result.Errors));
        return Ged70Parser.Read(new MemoryStream(result.OutputBytes!));
    }

    static string[] Tags(GedRecord structure) => [.. structure.Children.Select(c => $"{c.Tag} {c.Value}")];

    [Fact]
    public void Fact_DeletesTheNoteUnderTheName_WithItsCitations_AndLeavesTheNamesOwnCitationAndThePersonsNote()
    {
        var doc = AppliedTo(NameAndSharedNotes,
            """{ "op": "deleteNote", "record": "@I1@", "fact": "NAME", "note": "He was called Nat.", "deleteUncitedSources": true }""");

        var person = doc.ByXref["@I1@"];
        Assert.Equal(["SOUR @S2@", "NOTE He signed with a mark."], Tags(person.FirstChild("NAME")!));
        Assert.Equal("He was called Nat.", person.FirstChild("NOTE")!.FullValue());
        Assert.False(doc.ByXref.ContainsKey("@S1@"));
    }

    [Fact]
    public void WithoutFact_TheNoteUnderTheNameStays()
    {
        var doc = AppliedTo(NameAndSharedNotes, """{ "op": "deleteNote", "record": "@I1@", "note": "He was called Nat." }""");

        var person = doc.ByXref["@I1@"];
        Assert.Null(person.FirstChild("NOTE"));
        Assert.Equal(3, person.FirstChild("NAME")!.Children.Count);
    }

    [Fact]
    public void Fact_TwoNotesWithTheText_AreRefused_AndANoteNoFactHoldsIsANoOp()
    {
        var twice = RunOn(NameAndSharedNotes.Replace("He signed with a mark.", "He was called Nat."),
            """{ "op": "deleteNote", "record": "@I1@", "fact": "NAME", "note": "He was called Nat." }""");
        var absent = RunOn(NameAndSharedNotes, """{ "op": "deleteNote", "record": "@I1@", "fact": "NAME", "note": "He kept bees." }""");

        Assert.Contains("deleteNote NAME on @I1@: 2 notes under the record's NAME facts have that text", string.Join("; ", twice.Errors));
        Assert.Null(twice.OutputBytes);
        Assert.Contains("deleteNote NAME on @I1@: no-op (absent)", absent.Log);
    }

    [Fact]
    public void ASharedNote_LosesThePointer_AndStaysWhileAnotherRecordPointsToIt()
    {
        var doc = AppliedTo(NameAndSharedNotes,
            """{ "op": "deleteNote", "record": "@I1@", "note": "The Ash family kept the mill.", "deleteUncitedSources": true }""");

        Assert.Null(doc.ByXref["@I1@"].FirstChild("SNOTE"));
        Assert.Equal("@N1@", doc.ByXref["@I2@"].FirstChild("SNOTE")!.Value);
        Assert.True(doc.ByXref.ContainsKey("@N1@"));
        Assert.True(doc.ByXref.ContainsKey("@S3@"));
    }

    [Fact]
    public void ASharedNoteNothingPointsToAnyMore_IsDeleted_WithASourceItLeavesUncited()
    {
        var result = RunOn(NameAndSharedNotes, """
            { "op": "deleteNote", "record": "@I1@", "note": "The Ash family kept the mill.", "deleteUncitedSources": true },
            { "op": "deleteNote", "record": "@I2@", "note": "The Ash family kept the mill.", "deleteUncitedSources": true }
            """);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var doc = Ged70Parser.Read(new MemoryStream(result.OutputBytes!));
        Assert.False(doc.ByXref.ContainsKey("@N1@"));
        Assert.False(doc.ByXref.ContainsKey("@S3@"));
        Assert.Contains("deleteNote: shared note @N1@ deleted, now pointed to nowhere", result.Log);
    }
}
