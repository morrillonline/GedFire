using GedCore.Ged55;
using GedFire.Gen;

namespace GedCore.Tests;

/// <summary>Reads "OBJE @M…@" links into <see cref="GedMediaLink"/>s, driven through <see cref="ModelBuilder.Build"/>.</summary>
public class MediaLinkParserTests
{
    static GedModel Build(string gedText) => ModelBuilder.Build(Ged55Parser.Parse(gedText));

    const string Ged = """
        0 @M1@ OBJE
        1 TITL Wedding portrait
        1 FILE media/photo1.jpg
        2 FORM image/jpeg
        2 TITL First scan
        0 @I1@ INDI
        1 NAME John /Hearth/
        1 SEX M
        1 OBJE @M1@
        2 TITL Portrait override
        1 OBJE @M1@
        """;

    [Fact]
    public void DisplayTitle_PrefersLinkThenRecordThenFile()
    {
        var model = Build(Ged);
        var indi = model.Individuals["@I1@"];

        // Link[0] has its own TITL override.
        Assert.Equal("Portrait override", indi.Media[0].DisplayTitle);
        // Link[1] has no TITL override -> falls back to the record's TITL.
        Assert.Equal("Wedding portrait", indi.Media[1].DisplayTitle);

        // A media object with no record TITL falls back to its first file's TITL.
        string ged = """
            0 @M1@ OBJE
            1 FILE media/photo1.jpg
            2 FORM image/jpeg
            2 TITL Only the file has a title
            0 @I1@ INDI
            1 NAME John /Hearth/
            1 SEX M
            1 OBJE @M1@
            """;
        var m2 = Build(ged);
        Assert.Equal("Only the file has a title", m2.Individuals["@I1@"].Media[0].DisplayTitle);
    }

    [Fact]
    public void Crop_FullAndPartial_Parse_DanglingAndVoidLinksAreSkipped()
    {
        string ged = """
            0 @M1@ OBJE
            1 FILE media/photo1.jpg
            2 FORM image/jpeg
            0 @I1@ INDI
            1 NAME John /Hearth/
            1 SEX M
            1 OBJE @M1@
            2 CROP
            3 TOP 10
            3 LEFT 20
            3 HEIGHT 100
            3 WIDTH 200
            1 OBJE @M1@
            2 CROP
            3 TOP 5
            1 OBJE @M99@
            1 OBJE @VOID@
            """;
        var model = Build(ged);
        var indi = model.Individuals["@I1@"];

        // Only the two links to the existing @M1@ record resolve.
        Assert.Equal(2, indi.Media.Count);

        var fullCrop = indi.Media[0].Crop;
        Assert.NotNull(fullCrop);
        Assert.Equal(10, fullCrop!.Top);
        Assert.Equal(20, fullCrop.Left);
        Assert.Equal(100, fullCrop.Height);
        Assert.Equal(200, fullCrop.Width);

        var partialCrop = indi.Media[1].Crop;
        Assert.NotNull(partialCrop);
        Assert.Equal(5, partialCrop!.Top);
        Assert.Null(partialCrop.Left);
        Assert.Null(partialCrop.Height);
        Assert.Null(partialCrop.Width);
    }

    [Fact]
    public void ALinkWithoutACrop_HasNone_AndANonNumericCropSideIsAbsent()
    {
        var media = Build("""
            0 @M1@ OBJE
            1 FILE media/photo1.jpg
            2 FORM image/jpeg
            0 @I1@ INDI
            1 OBJE @M1@
            1 OBJE @M1@
            2 CROP
            3 TOP ten
            3 LEFT 7
            """).Individuals["@I1@"].Media;

        Assert.Null(media[0].Crop);
        Assert.Equal(new GedCrop(null, 7, null, null), media[1].Crop);
    }

    [Fact]
    public void FamilyAndEventLinks_AreReadLikeAPersonsLinks()
    {
        var model = Build("""
            0 @M1@ OBJE
            1 FILE media/certificate.jpg
            2 FORM image/jpeg
            0 @F1@ FAM
            1 OBJE @M1@
            2 TITL Family photo
            1 MARR
            2 OBJE @M1@
            3 TITL Certificate
            """);
        var family = model.Families["@F1@"];

        Assert.Equal("Family photo", Assert.Single(family.Media).Title);
        var marriageLink = Assert.Single(family.Marriage!.Media);
        Assert.Same(model.Media["@M1@"], marriageLink.Target);
        Assert.Equal("Certificate", marriageLink.Title);
    }

    [Fact]
    public void AnInlineObjeWithoutAPointer_IsSkipped()
    {
        var person = Build("""
            0 @I1@ INDI
            1 OBJE
            2 FILE media/inline.jpg
            3 FORM image/jpeg
            """).Individuals["@I1@"];

        Assert.Empty(person.Media);
    }
}
