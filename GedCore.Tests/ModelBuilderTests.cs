using GedCore.Ged55;
using GedFire.Gen;

namespace GedCore.Tests;

/// <summary>Orchestrates the passes that turn a parsed <see cref="GedCore.GedDocument"/> into a <see cref="GedModel"/>.</summary>
public class ModelBuilderTests
{
    static GedModel Build(string gedText) => ModelBuilder.Build(Ged55Parser.Parse(gedText));

    [Fact]
    public void ADocumentWithNoRecords_BuildsAnEmptyModel()
    {
        var model = Build("0 HEAD\n0 TRLR");

        Assert.Empty(model.Individuals);
        Assert.Empty(model.Families);
        Assert.Empty(model.Sources);
        Assert.Empty(model.Media);
        Assert.Empty(model.GedcomFamilies);
        Assert.Empty(model.SortedIndividuals);
    }

    [Fact]
    public void EachRecordKind_IsIndexedByItsXref()
    {
        var model = Build("""
            0 @I1@ INDI
            0 @F1@ FAM
            0 @S1@ SOUR
            0 @M1@ OBJE
            1 FILE media/photo.jpg
            """);

        Assert.Equal("@I1@", model.Individuals["@I1@"].Xref);
        Assert.Equal("@F1@", model.Families["@F1@"].Xref);
        Assert.Equal("@S1@", model.Sources["@S1@"].Xref);
        Assert.Equal("@M1@", model.Media["@M1@"].Xref);
    }

    [Fact]
    public void AMediaObjectWithoutAnXref_IsNotIndexed()
    {
        var model = Build("""
            0 OBJE
            1 FILE media/photo.jpg
            """);

        Assert.Empty(model.Media);
    }

    [Fact]
    public void GedcomFamilies_KeepDocumentOrder_WhateverTheXrefs()
    {
        var model = Build("""
            0 @F3@ FAM
            0 @F1@ FAM
            0 @F2@ FAM
            """);

        Assert.Equal(["@F3@", "@F1@", "@F2@"], model.GedcomFamilies.Select(f => f.Xref));
    }

    [Fact]
    public void SortedIndividuals_AreOrderedBySurnameThenGivenNamesThenBirthYear()
    {
        var model = Build("""
            0 @I1@ INDI
            1 NAME Mary /Vale/
            1 BIRT
            2 DATE 1850
            0 @I2@ INDI
            1 NAME Ada /Vale/
            1 BIRT
            2 DATE 1860
            0 @I3@ INDI
            1 NAME Ada /Vale/
            1 BIRT
            2 DATE 1840
            0 @I4@ INDI
            1 NAME Zoe /Abel/
            """);

        Assert.Equal(["@I4@", "@I3@", "@I2@", "@I1@"], model.SortedIndividuals.Select(i => i.Xref));
    }

    [Fact]
    public void PointersToRecordsDefinedLater_AreResolved_AndTheIndexIsSortedAfterwards()
    {
        var model = Build("""
            0 @F1@ FAM
            1 HUSB @I2@
            1 CHIL @I1@
            0 @I2@ INDI
            1 NAME Bran /Aldous/
            0 @I1@ INDI
            1 NAME Cora /Aldous/
            1 FAMC @F1@
            """);

        Assert.Equal(["@I2@", "@I1@"], model.SortedIndividuals.Select(i => i.Xref));
        Assert.Same(model.Individuals["@I1@"], model.Families["@F1@"].Children.Single());
    }

    [Fact]
    public void BuildingTheSameDocumentTwice_GivesIndependentModels()
    {
        var document = Ged55Parser.Parse("""
            0 @F1@ FAM
            1 CHIL @I1@
            0 @I1@ INDI
            1 NAME Ada /Vale/
            1 NOTE @N1@
            0 @N1@ NOTE Shared.
            """);

        var first = ModelBuilder.Build(document);
        var second = ModelBuilder.Build(document);

        Assert.NotSame(first.Individuals["@I1@"], second.Individuals["@I1@"]);
        Assert.Same(second.Individuals["@I1@"], second.Families["@F1@"].Children.Single());
        Assert.Equal("Shared.", Assert.Single(second.Individuals["@I1@"].NarrativeNotes).Text);
    }
}
