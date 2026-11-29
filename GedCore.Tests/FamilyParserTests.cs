using GedCore.Ged55;
using GedFire.Gen;

namespace GedCore.Tests;

/// <summary>Reads a FAM record into a <see cref="GedFamily"/>, driven through <see cref="ModelBuilder.Build"/>.</summary>
public class FamilyParserTests
{
    static GedModel Build(string gedText) => ModelBuilder.Build(Ged55Parser.Parse(gedText));

    [Fact]
    public void TheFirstMarriage_IsTheFamilysMarriage_AndALaterOneIsKeptAmongItsOtherFacts()
    {
        var family = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @F1@ FAM
            1 MARR
            2 DATE 1828
            1 MARR
            2 DATE 1830
            1 ENGA
            2 DATE 1827
            """)).Families["@F1@"];

        Assert.Equal("1828", family.Marriage!.Date);
        Assert.Equal(["MARR 1830", "ENGA 1827"], family.OtherEvents.Select(e => $"{e.Tag} {e.Date}"));
    }

    [Fact]
    public void VoidChil_BuildsWithRemainingChildren_DoesNotThrow()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @I1@ INDI
            1 NAME Parent /Test/
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Kid /Test/
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @VOID@
            1 CHIL @I2@
            """));

        var fam = model.Families["@F1@"];
        Assert.Single(fam.Children);
        Assert.Equal("@I2@", fam.Children[0].Xref);
    }

    [Fact]
    public void VoidHusbAndWife_LeaveFamilyMembersAbsent()
    {
        var model = ModelBuilder.Build(Ged55Parser.Parse("""
            0 @F1@ FAM
            1 HUSB @VOID@
            1 WIFE @VOID@
            """));

        var fam = model.Families["@F1@"];
        Assert.Null(fam.Husband);
        Assert.Null(fam.Wife);
    }

    [Fact]
    public void ADivorce_IsKeptSeparately_AndOtherFactsAreKeptInDocumentOrder()
    {
        var family = Build("""
            0 @F1@ FAM
            1 CENS
            2 DATE 1850
            1 DIV
            2 DATE 1855
            1 RESI
            2 PLAC Salem
            1 EVEN Reunion
            """).Families["@F1@"];

        Assert.Equal("1855", family.Divorce!.Date);
        Assert.Null(family.Marriage);
        Assert.Equal(["CENS", "RESI", "EVEN"], family.OtherEvents.Select(e => e.Tag));
    }

    [Fact]
    public void ACitationOnTheFamilyItself_IsKeptApartFromTheMarriagesCitations()
    {
        var family = Build("""
            0 @S1@ SOUR
            1 TITL Town records
            0 @S2@ SOUR
            1 TITL Church book
            0 @F1@ FAM
            1 SOUR @S1@
            2 PAGE p. 3
            1 MARR
            2 SOUR @S2@
            """).Families["@F1@"];

        var cited = Assert.Single(family.Sources);
        Assert.Equal(("Town records", "p. 3"), (cited.Title, cited.Page));
        Assert.Equal("Church book", Assert.Single(family.Marriage!.Sources).Title);
    }

    [Fact]
    public void AFamilyWithNoMembersOrFacts_IsStillBuilt()
    {
        var family = Build("""
            0 @F1@ FAM
            """).Families["@F1@"];

        Assert.Null(family.Husband);
        Assert.Null(family.Wife);
        Assert.Empty(family.Children);
        Assert.Empty(family.OtherEvents);
        Assert.Empty(family.NarrativeNotes);
    }
}
