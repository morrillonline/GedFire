using GedCore.Ged55;
using GedFire.Gen;

namespace GedCore.Tests;

/// <summary>Reads an INDI record into a <see cref="GedIndividual"/>, driven through <see cref="ModelBuilder.Build"/>.</summary>
public class IndividualParserTests
{
    static GedIndividual Person(string gedText) => ModelBuilder.Build(Ged55Parser.Parse(gedText)).Individuals["@I1@"];

    [Fact]
    public void AnUnknownGivenName_IsStoredAsWritten_WhateverTheOrderOfNameAndSex()
    {
        var sexAfterName = Person("""
            0 @I1@ INDI
            1 NAME Unknown /Smith/
            1 SEX F
            """);
        var sexBeforeName = Person("""
            0 @I1@ INDI
            1 SEX F
            1 NAME Unknown /Smith/
            """);

        foreach (var person in new[] { sexAfterName, sexBeforeName })
        {
            Assert.Equal("Unknown", person.FirstName);
            Assert.Equal("Unknown Smith", person.Fullname);
        }
    }

    [Fact]
    public void TheFirstName_IsThePersonsName_AndALaterNameIsNotRead()
    {
        var person = Person("""
            0 @I1@ INDI
            1 NAME Barnaby /Quillfeather/
            2 SOUR @S1@
            1 NAME Barney /Quill/
            2 SOUR @S2@
            0 @S1@ SOUR
            1 TITL Parish register
            0 @S2@ SOUR
            1 TITL Tavern ledger
            """);

        Assert.Equal("Barnaby Quillfeather", person.Fullname);
        Assert.Equal("Quillfeather", person.LastNameRaw);
        Assert.Equal("Parish register", Assert.Single(person.NameSources).Title);
    }

    [Fact]
    public void TheFirstBirthAndDeath_AreKept()
    {
        var person = Person("""
            0 @I1@ INDI
            1 NAME Barnaby /Quillfeather/
            1 BIRT
            2 DATE 4 MAR 1801
            1 BIRT
            2 DATE ABT 1805
            1 DEAT
            2 DATE 9 SEP 1870
            1 DEAT
            2 DATE AFT 1869
            """);

        Assert.Equal("4 MAR 1801", person.Birth!.Date);
        Assert.Equal("9 SEP 1870", person.Death!.Date);
    }

    [Fact]
    public void TheFirstParentFamily_IsKept_SkippingAVoidPointer()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @I1@ INDI
            1 NAME Barnaby /Quillfeather/
            1 FAMC @VOID@
            1 FAMC @F1@
            1 FAMC @F2@
            0 @F1@ FAM
            1 CHIL @I1@
            0 @F2@ FAM
            1 CHIL @I1@
            """));

        Assert.Equal("@F1@", model.Individuals["@I1@"].FamChild!.Xref);
    }

    [Theory]
    [InlineData("M", "M", true, true)]
    [InlineData("F", "F", false, true)]
    [InlineData("X", "X", false, false)]
    [InlineData("U", null, false, false)]
    public void MFAndX_AreRecorded_AndOnlyMAndFCountAsMaleOrFemale(string recorded, string? sex, bool isMale, bool maleOrFemale)
    {
        var person = Person($"""
            0 @I1@ INDI
            1 NAME Ottoline /Marrowby/
            1 SEX {recorded}
            """);

        Assert.Equal((sex, isMale, maleOrFemale), (person.Sex, person.IsMale, person.SexRecorded));
    }

    [Fact]
    public void ATitle_PrefixesTheName_AndIsKeptAsAnAttribute()
    {
        var person = Person("""
            0 @I1@ INDI
            1 NAME Ezra /Vale/
            1 TITL Deacon
            """);

        Assert.Equal("Deacon", person.Title);
        Assert.Equal("Deacon", Assert.Single(person.Attributes, a => a.Tag == "TITL").Value);
    }

    [Fact]
    public void ANameWithSlashes_IsSplitIntoFirstMiddleAndLastName()
    {
        var person = Person("""
            0 @I1@ INDI
            1 NAME Ottoline Mabel /Marrowby/
            """);

        Assert.Equal(("Ottoline", "Mabel", "Marrowby", "Ottoline Mabel Marrowby"),
            (person.FirstName, person.MiddleName, person.LastNameRaw, person.Fullname));
    }

    [Fact]
    public void ANameWithoutSlashes_IsTheWholeLastName()
    {
        var person = Person("""
            0 @I1@ INDI
            1 NAME Wanderer
            """);

        Assert.Equal(("Wanderer", "Wanderer"), (person.Fullname, person.LastNameRaw));
    }

    [Fact]
    public void ARestriction_IsTrimmedAndUpperCased()
    {
        var person = Person("""
            0 @I1@ INDI
            1 NAME Ottoline /Marrowby/
            1 RESN  confidential 
            """);

        Assert.Equal("CONFIDENTIAL", person.Restriction);
    }

    [Fact]
    public void EachKindOfFact_IsFiledInItsOwnPlace()
    {
        var person = Person("""
            0 @I1@ INDI
            1 NAME Ottoline /Marrowby/
            1 WILL
            2 DATE 1 MAY 1890
            1 PROB
            2 DATE 2 JUN 1890
            1 CENS
            2 DATE 1880
            1 RESI
            2 PLAC Salem
            1 BURI
            2 DATE 3 MAY 1890
            1 EVEN Reunion
            1 MARR
            1 OCCU Cooper
            1 NMR 0
            1 NMR 2
            """);

        Assert.Equal("1 MAY 1890", person.Will!.Date);
        Assert.Equal("2 JUN 1890", person.Probate!.Date);
        Assert.Equal(["CENS", "RESI"], person.Census.Select(e => e.Tag));
        Assert.Equal(["BURI", "EVEN", "MARR"], person.OtherEvents.Select(e => e.Tag));
        Assert.Equal(["OCCU", "NMR"], person.Attributes.Select(e => e.Tag));
        Assert.Equal("0", person.NeverMarried!.Value);
    }

    [Fact]
    public void ANeverMarriedAnswer_IsTheFirstNmrOfZero_AndOtherCountsAreAttributes()
    {
        var person = Person("""
            0 @I1@ INDI
            1 NAME Ottoline /Marrowby/
            1 NMR 3
            """);

        Assert.Null(person.NeverMarried);
        Assert.Equal("3", Assert.Single(person.Attributes, a => a.Tag == "NMR").Value);
    }

    [Fact]
    public void SpouseFamilies_AreLinkedInDocumentOrder_AndUnknownOnesAreSkipped()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @I1@ INDI
            1 NAME Barnaby /Quillfeather/
            1 FAMS @F2@
            1 FAMS @F9@
            1 FAMS @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            0 @F2@ FAM
            1 HUSB @I1@
            """));

        Assert.Equal(["@F2@", "@F1@"], model.Individuals["@I1@"].FamSpouse.Select(f => f.Xref));
    }
}
