using GedCore.Ged55;
using GedFire.Gen;

namespace GedCore.Tests;

/// <summary>Reads NOTE substructures into narrative notes, driven through <see cref="ModelBuilder.Build"/>.</summary>
public class NoteParserTests
{
    static GedModel Build(string gedText) => ModelBuilder.Build(Ged55Parser.Parse(gedText));

    [Fact]
    public void PlainNote_IsNotTreatedAsPointer()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @I1@ INDI
            1 NAME John /Smith/
            1 NOTE Contact me at name@example.com about this line.
            """));
        Assert.Equal("Contact me at name@example.com about this line.",
            Assert.Single(model.Individuals["@I1@"].NarrativeNotes).Text);
    }

    [Fact]
    public void PersonNotes_RetainAllNotesInGedcomOrder()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @S1@ SOUR
            1 TITL Family papers
            0 @I1@ INDI
            1 NAME John /Smith/
            1 NOTE First biography entry.
            1 NOTE Second biography entry.
            2 SOUR @S1@
            1 NOTE Third biography entry.
            """));

        var notes = model.Individuals["@I1@"].NarrativeNotes;
        Assert.Equal(["First biography entry.", "Second biography entry.", "Third biography entry."],
            notes.Select(note => note.Text));
        Assert.Empty(notes[0].Sources);
        Assert.Single(notes[1].Sources);
        Assert.Empty(notes[2].Sources);
    }

    [Fact]
    public void FamilyNotes_AreParsedInGedcomOrder()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @F1@ FAM
            1 NOTE Research remark on the family.
            1 NOTE Second remark.
            """));

        Assert.Equal(["Research remark on the family.", "Second remark."],
            model.Families["@F1@"].NarrativeNotes.Select(note => note.Text));
    }

    [Fact]
    public void VoidSnote_ProducesNoNote()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @I1@ INDI
            1 NAME John /Smith/
            1 SNOTE @VOID@
            """));
        Assert.Empty(model.Individuals["@I1@"].NarrativeNotes);
    }

    [Fact]
    public void EscapedNoteTextShapedLikeAPointer_StaysNoteText()
    {
        // Pointer-ness must be decided on the raw payload: "@@VOID@" and
        // "@@N1@" are ESCAPED TEXT whose logical values ("@VOID@", "@N1@")
        // merely look pointer-shaped after un-escaping.
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @I1@ INDI
            1 NAME John /Smith/
            1 NOTE @@VOID@
            0 @I2@ INDI
            1 NAME Jane /Smith/
            1 NOTE @@N1@
            """));

        Assert.Equal("@VOID@", Assert.Single(model.Individuals["@I1@"].NarrativeNotes).Text);
        Assert.Equal("@N1@", Assert.Single(model.Individuals["@I2@"].NarrativeNotes).Text);
    }

    [Fact]
    public void AnInlineNote_JoinsMultipleLines_AndKeepsOnlyAHtmlMime()
    {
        var notes = Build("""
            0 @I1@ INDI
            1 NAME John /Smith/
            1 NOTE Plain first line
            2 CONT second line.
            1 NOTE Named after <i>The Odyssey</i>.
            2 MIME text/html
            1 NOTE Marked plain.
            2 MIME text/plain
            """).Individuals["@I1@"].NarrativeNotes;

        Assert.Equal(["Plain first line\nsecond line.", "Named after <i>The Odyssey</i>.", "Marked plain."],
            notes.Select(n => n.Text));
        Assert.Equal(new string?[] { null, "text/html", null }, notes.Select(n => n.Mime));
    }

    [Fact]
    public void ANoteWithSeveralCitations_KeepsThemAllOnThatNote()
    {
        var note = Assert.Single(Build("""
            0 @S1@ SOUR
            1 TITL Family papers
            0 @S2@ SOUR
            1 TITL Town records
            0 @F1@ FAM
            1 NOTE Moved west in 1840.
            2 SOUR @S1@
            2 SOUR @S2@
            """).Families["@F1@"].NarrativeNotes);

        Assert.Equal(["Family papers", "Town records"], note.Sources.Select(s => s.Title));
    }

    [Fact]
    public void ANameLevelNote_IsPositionedAmongTheNamesCitations_AndIsNotAPersonNote()
    {
        var person = Build("""
            0 @S1@ SOUR
            1 TITL Parish register
            0 @I1@ INDI
            1 NAME Ada /Vale/
            2 SOUR @S1@
            2 NOTE Known as Addie.
            2 NOTE Later called Ada May.
            3 SOUR @S1@
            3 SOUR @S1@
            """).Individuals["@I1@"];

        Assert.Empty(person.NarrativeNotes);
        Assert.Equal([false, true, true, true], person.NameSources.Select(s => s.IsNote));
        Assert.Equal(["", "Known as Addie.", "Later called Ada May.", ""], person.NameSources.Select(s => s.DataText));
    }
}
