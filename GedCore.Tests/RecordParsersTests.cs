using GedCore.Ged55;
using GedFire.Gen;

namespace GedCore.Tests;

/// <summary>Reads the level-0 SOUR and OBJE records, driven through <see cref="ModelBuilder.Build"/>.</summary>
public class RecordParsersTests
{
    static GedModel Build(string gedText) => ModelBuilder.Build(Ged55Parser.Parse(gedText));

    [Fact]
    public void MediaObject_CollectsFilesAndFields()
    {
        var model = Build("""
            0 @M1@ OBJE
            1 TITL Wedding portrait
            1 FILE media/photo1.jpg
            2 FORM image/jpeg
            2 TITL First scan
            1 FILE media/photo2.jpg
            2 FORM image/jpeg
            3 MEDI PHOTO
            """);

        var media = Assert.Single(model.Media.Values);
        Assert.Equal("Wedding portrait", media.Title);
        Assert.Equal(2, media.Files.Count);

        Assert.Equal("media/photo1.jpg", media.Files[0].Path);
        Assert.Equal("image/jpeg", media.Files[0].MediaType);
        Assert.Null(media.Files[0].Medium);
        Assert.Equal("First scan", media.Files[0].Title);

        Assert.Equal("media/photo2.jpg", media.Files[1].Path);
        Assert.Equal("PHOTO", media.Files[1].Medium);
    }

    [Fact]
    public void AMediaObjectWithNoTitleOrForm_HasEmptyFieldsRatherThanFailing()
    {
        var media = Build("""
            0 @M1@ OBJE
            1 FILE media/bare.jpg
            """).Media["@M1@"];

        Assert.Null(media.Title);
        var file = Assert.Single(media.Files);
        Assert.Equal("media/bare.jpg", file.Path);
        Assert.Equal("", file.MediaType);
        Assert.Null(file.Medium);
        Assert.Null(file.Title);
    }

    [Fact]
    public void ASourceRecord_CollectsAuthorTitlePublicationAndNote()
    {
        var source = Build("""
            0 @S1@ SOUR
            1 AUTH Mabel Ferris
            1 TITL Vital Records of Salem
            2 CONT Volume 2
            1 PUBL Salem: Essex Institute, 1925
            1 NOTE First line.
            2 CONT Second line.
            """).Sources["@S1@"];

        Assert.Equal("@S1@", source.Xref);
        Assert.Equal("Mabel Ferris", source.Author);
        Assert.Equal("Vital Records of Salem\nVolume 2", source.Title);
        Assert.Equal("Salem: Essex Institute, 1925", source.Publication);
        Assert.Equal("First line.\nSecond line.", source.NoteRaw);
    }

    [Fact]
    public void ASourceRecordWithOnlyATitle_HasEmptyOtherFields()
    {
        var source = Build("""
            0 @S1@ SOUR
            1 TITL County Census
            """).Sources["@S1@"];

        Assert.Equal("County Census", source.Title);
        Assert.Equal(("", "", ""), (source.Author, source.Publication, source.NoteRaw));
    }
}
