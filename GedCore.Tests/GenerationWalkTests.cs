using GedFire.Gen;
using GedFire.TargetSelection;

namespace GedCore.Tests;

public class GenerationWalkTests
{
    // Sarah's parents John Ashby and Mary Cole; John's parents Thomas Ashby and Ann Reed; Mary's parents Henry Cole and
    // Jane Pike. Sarah and her husband Eli Pike have a son Amos Pike, whose son is Asa Pike.
    static readonly GedModel Tree = MatchTestModels.Build("""
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Sarah /Ashby/
        1 FAMC @F1@
        1 FAMS @F4@
        0 @I2@ INDI
        1 NAME John /Ashby/
        1 FAMC @F2@
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Mary /Cole/
        1 FAMC @F3@
        1 FAMS @F1@
        0 @I4@ INDI
        1 NAME Thomas /Ashby/
        1 FAMS @F2@
        0 @I5@ INDI
        1 NAME Ann /Reed/
        1 FAMS @F2@
        0 @I6@ INDI
        1 NAME Henry /Cole/
        1 FAMS @F3@
        0 @I7@ INDI
        1 NAME Jane /Pike/
        1 FAMS @F3@
        0 @I8@ INDI
        1 NAME Eli /Pike/
        1 FAMS @F4@
        0 @I9@ INDI
        1 NAME Amos /Pike/
        1 FAMC @F4@
        1 FAMS @F5@
        0 @I10@ INDI
        1 NAME Asa /Pike/
        1 FAMC @F5@
        0 @F1@ FAM
        1 HUSB @I2@
        1 WIFE @I3@
        1 CHIL @I1@
        0 @F2@ FAM
        1 HUSB @I4@
        1 WIFE @I5@
        1 CHIL @I2@
        0 @F3@ FAM
        1 HUSB @I6@
        1 WIFE @I7@
        1 CHIL @I3@
        0 @F4@ FAM
        1 HUSB @I8@
        1 WIFE @I1@
        1 CHIL @I9@
        0 @F5@ FAM
        1 HUSB @I9@
        1 CHIL @I10@
        0 TRLR
        """);

    static List<(string Xref, int Generation)> Walk(WalkDirection direction, int count, params string[] surnames) =>
        [.. GenerationWalk.Walk(Tree.Individuals["@I1@"], new GenerationWalkRequest(direction, count, surnames))
            .Select(p => (p.Xref, p.Generation))];

    [Fact]
    public void Ancestors_AreListedByGeneration_UpToTheCount()
    {
        Assert.Equal([("@I2@", 1), ("@I3@", 1), ("@I4@", 2), ("@I5@", 2), ("@I6@", 2), ("@I7@", 2)], Walk(WalkDirection.Ancestors, 2));
        Assert.Equal([("@I2@", 1), ("@I3@", 1)], Walk(WalkDirection.Ancestors, 1));
    }

    [Fact]
    public void Descendants_AreListedByGeneration_UpToTheCount() =>
        Assert.Equal([("@I9@", 1), ("@I10@", 2)], Walk(WalkDirection.Descendants, 5));

    [Fact]
    public void WithSurnames_ALineEndsAtAPersonBornToAnotherName_WhoIsStillListed() =>
        Assert.Equal([("@I2@", 1), ("@I3@", 1), ("@I4@", 2), ("@I5@", 2)], Walk(WalkDirection.Ancestors, 2, "ashby"));

    [Fact]
    public void EachPerson_CarriesTheirSpouses()
    {
        var walked = GenerationWalk.Walk(Tree.Individuals["@I2@"], new GenerationWalkRequest(WalkDirection.Descendants, 1, []));

        var sarah = Assert.Single(walked);
        Assert.Equal("Sarah Ashby", sarah.Name);
        Assert.Equal(["@I8@"], sarah.Spouses);
    }

    [Fact]
    public void APersonReachedTwice_IsListedOnce_AtTheNearestGeneration()
    {
        // Ann's son Eli marries her granddaughter Sarah: their son Amos is reached through Eli at generation 2 and
        // through Sarah at generation 3.
        var cousins = MatchTestModels.Build("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Ann /Reed/
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME John /Ashby/
            1 FAMC @F1@
            1 FAMS @F2@
            0 @I3@ INDI
            1 NAME Sarah /Ashby/
            1 FAMC @F2@
            1 FAMS @F3@
            0 @I4@ INDI
            1 NAME Eli /Ashby/
            1 FAMC @F1@
            1 FAMS @F3@
            0 @I5@ INDI
            1 NAME Amos /Ashby/
            1 FAMC @F3@
            0 @F1@ FAM
            1 WIFE @I1@
            1 CHIL @I2@
            1 CHIL @I4@
            0 @F2@ FAM
            1 HUSB @I2@
            1 CHIL @I3@
            0 @F3@ FAM
            1 HUSB @I4@
            1 WIFE @I3@
            1 CHIL @I5@
            0 TRLR
            """);

        var walked = GenerationWalk.Walk(cousins.Individuals["@I1@"], new GenerationWalkRequest(WalkDirection.Descendants, 3, []));

        Assert.Equal([("@I2@", 1), ("@I4@", 1), ("@I3@", 2), ("@I5@", 2)], walked.Select(p => (p.Xref, p.Generation)));
    }
}
