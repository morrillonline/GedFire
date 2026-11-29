using GedCore.Ged55;
using GedFire.Gen;

namespace GedCore.Tests;

/// <summary>Second pass: resolves xrefs into object references, driven through <see cref="ModelBuilder.Build"/>.</summary>
public class PointerResolverTests
{
    static GedModel Build(string gedText) => ModelBuilder.Build(Ged55Parser.Parse(gedText));

    [Fact]
    public void NotePointer_55Style_ResolvesToRecordText()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @I1@ INDI
            1 NAME John /Smith/
            1 NOTE @N1@
            0 @N1@ NOTE Shared note text.
            1 CONT Second line.
            """));
        Assert.Equal("Shared note text.\nSecond line.",
            Assert.Single(model.Individuals["@I1@"].NarrativeNotes).Text);
    }

    [Fact]
    public void SnotePointer_70Style_ResolvesToRecordText()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @I1@ INDI
            1 NAME John /Smith/
            1 SNOTE @N1@
            0 @N1@ SNOTE Shared note text.
            """));
        Assert.Equal("Shared note text.", Assert.Single(model.Individuals["@I1@"].NarrativeNotes).Text);
    }

    [Fact]
    public void SnotePointer_HtmlMime_IsPreserved()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @I1@ INDI
            1 NAME John /Smith/
            1 SNOTE @N1@
            0 @N1@ SNOTE Named after <i>The Odyssey</i>.
            1 MIME text/html
            """));
        var note = Assert.Single(model.Individuals["@I1@"].NarrativeNotes);
        Assert.Equal("text/html", note.Mime);
    }

    [Fact]
    public void DanglingNotePointer_KeepsLiteralValue()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @I1@ INDI
            1 NAME John /Smith/
            1 NOTE @N9@
            """));
        Assert.Equal("@N9@", Assert.Single(model.Individuals["@I1@"].NarrativeNotes).Text);
    }

    [Fact]
    public void FamilyNotePointer_ResolvesToSharedRecordText()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @F1@ FAM
            1 SNOTE @N1@
            0 @N1@ SNOTE Shared family note.
            """));

        Assert.Equal("Shared family note.",
            Assert.Single(model.Families["@F1@"].NarrativeNotes).Text);
    }

    [Fact]
    public void ASharedNoteDefinedAfterItsPointer_StillResolves()
    {
        var model = Build("""
            0 @F1@ FAM
            1 NOTE @N1@
            0 @I1@ INDI
            1 SNOTE @N1@
            0 @N1@ SNOTE Defined last.
            """);

        Assert.Equal("Defined last.", Assert.Single(model.Families["@F1@"].NarrativeNotes).Text);
        Assert.Equal("Defined last.", Assert.Single(model.Individuals["@I1@"].NarrativeNotes).Text);
    }

    [Fact]
    public void FamilyPointers_ResolveToTheModelsOwnRecords()
    {
        var model = Build("""
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I4@
            1 CHIL @I3@
            0 @I1@ INDI
            1 FAMS @F1@
            0 @I2@ INDI
            1 FAMS @F1@
            0 @I3@ INDI
            1 FAMC @F1@
            0 @I4@ INDI
            1 FAMC @F1@
            """);
        var family = model.Families["@F1@"];

        Assert.Same(model.Individuals["@I1@"], family.Husband);
        Assert.Same(model.Individuals["@I2@"], family.Wife);
        Assert.Equal(["@I4@", "@I3@"], family.Children.Select(c => c.Xref));
        Assert.Same(family, model.Individuals["@I1@"].FamSpouse.Single());
        Assert.Same(family, model.Individuals["@I3@"].FamChild);
    }

    [Fact]
    public void DanglingFamilyPointers_ResolveToNothing()
    {
        var model = Build("""
            0 @F1@ FAM
            1 HUSB @I9@
            1 WIFE @I8@
            1 CHIL @I7@
            0 @I1@ INDI
            1 FAMS @F9@
            1 FAMC @F8@
            """);

        var family = model.Families["@F1@"];
        Assert.Null(family.Husband);
        Assert.Null(family.Wife);
        Assert.Empty(family.Children);
        Assert.Empty(model.Individuals["@I1@"].FamSpouse);
        Assert.Null(model.Individuals["@I1@"].FamChild);
    }

    [Fact]
    public void IndividualLinks_ResolveInOrder_FirstIsPortrait()
    {
        var model = Build("""
            0 @M1@ OBJE
            1 TITL Wedding portrait
            1 FILE media/photo1.jpg
            2 FORM image/jpeg
            0 @M2@ OBJE
            1 FILE media/photo2.jpg
            2 FORM image/jpeg
            0 @I1@ INDI
            1 NAME John /Hearth/
            1 SEX M
            1 OBJE @M1@
            2 TITL Portrait override
            1 OBJE @M2@
            """);
        var indi = model.Individuals["@I1@"];

        Assert.Equal(2, indi.Media.Count);
        var portrait = indi.Media[0];
        Assert.Same(model.Media["@M1@"], portrait.Target);
        Assert.Equal("Portrait override", portrait.Title);
        Assert.Same(model.Media["@M2@"], indi.Media[1].Target);
    }

    [Fact]
    public void ALinkToAMissingOrVoidMediaObject_YieldsNoLink()
    {
        var model = Build("""
            0 @I1@ INDI
            1 OBJE @M99@
            1 OBJE @VOID@
            0 @F1@ FAM
            1 OBJE @M99@
            1 MARR
            2 OBJE @M99@
            """);

        Assert.Empty(model.Individuals["@I1@"].Media);
        Assert.Empty(model.Families["@F1@"].Media);
        Assert.Empty(model.Families["@F1@"].Marriage!.Media);
    }

    [Fact]
    public void ACitation_TakesItsFieldsFromTheGlobalSource()
    {
        var citation = Assert.Single(Build("""
            0 @S1@ SOUR
            1 AUTH Mabel Ferris
            1 TITL Vital Records of Salem
            1 PUBL Salem: Essex Institute, 1925
            0 @I1@ INDI
            1 BIRT
            2 SOUR @S1@
            3 PAGE p. 12
            """).Individuals["@I1@"].Birth!.Sources);

        Assert.NotNull(citation.GlobalSource);
        Assert.Equal("@S1@", citation.GlobalSource!.Xref);
        Assert.Equal(("Mabel Ferris", "Vital Records of Salem", "Salem: Essex Institute, 1925", "p. 12"),
            (citation.Author, citation.Title, citation.Publication, citation.Page));
    }

    [Fact]
    public void ACitationOfAMissingSource_IsLeftUnresolved()
    {
        var citation = Assert.Single(Build("""
            0 @I1@ INDI
            1 BIRT
            2 SOUR @S9@
            3 PAGE p. 12
            """).Individuals["@I1@"].Birth!.Sources);

        Assert.Null(citation.GlobalSource);
        Assert.Equal("", citation.Title);
        Assert.Equal("p. 12", citation.Page);
    }

    [Fact]
    public void ASourcesFtmDirectives_GiveTheCitationItsNoteAndShortCitation()
    {
        var citation = Assert.Single(Build("""
            0 @S1@ SOUR
            1 TITL Vital Records of Roxbury
            1 NOTE Vital Records of Roxbury (Salem, 1925), Source Medium: Book
            2 CONT SHORTCITATION: Roxbury VR|
            2 CONT .
            0 @I1@ INDI
            1 BIRT
            2 SOUR @S1@
            """).Individuals["@I1@"].Birth!.Sources);

        Assert.Equal("Vital Records of Roxbury (Salem, 1925), Source Medium: Book", citation.Note);
        Assert.Equal("Roxbury VR", citation.ShortCitation);
        Assert.False(citation.NoCitation);
        Assert.False(citation.IsNote);
    }

    [Fact]
    public void ANoCitationSource_MakesItsCitationsBodyTextNotFootnotes()
    {
        var citation = Assert.Single(Build("""
            0 @S1@ SOUR
            1 TITL Personal note
            1 NOTE NOCITATION:TRUE|Research prose.
            0 @I1@ INDI
            1 BIRT
            2 SOUR @S1@
            """).Individuals["@I1@"].Birth!.Sources);

        Assert.Equal("Research prose.", citation.Note);
        Assert.True(citation.NoCitation);
        Assert.True(citation.IsNote);
    }

    [Fact]
    public void ACitationsOwnShortCitation_SurvivesASourceWithoutOne()
    {
        var citation = Assert.Single(Build("""
            0 @S1@ SOUR
            1 TITL Census
            1 NOTE Census, 1850
            0 @I1@ INDI
            1 BIRT
            2 SOUR @S1@
            3 DATA
            4 TEXT SHORTCITATION:Cen 1850|Household 12.
            """).Individuals["@I1@"].Birth!.Sources);

        Assert.Equal("Cen 1850", citation.ShortCitation);
        Assert.Equal("Household 12.", citation.DataText);
        Assert.Equal("Census, 1850", citation.Note);
    }
}
