using GedCore.Apply;
using GedCore.Ged70;
using GedCore.Proposals;

namespace GedCore.Tests;

/// <summary>TreeLosses: what one tree holds that the same tree after a changeset no longer holds as it was.</summary>
public class TreeLossesTests
{
    private const string Held = """
        0 @I1@ INDI
        1 NAME Mercy /Ash/
        1 BIRT
        2 DATE 1795
        2 SOUR @S1@
        3 PAGE p. 1
        1 FAMS @F1@
        0 @S1@ SOUR
        1 TITL Town register
        """;

    private static IReadOnlyList<TreeLoss> Between(string before, string after)
    {
        static GedDocument Read(string records) =>
            Ged70Parser.Parse("0 HEAD\n1 GEDC\n2 VERS 7.0\n" + records.ReplaceLineEndings("\n").Trim() + "\n0 TRLR\n");
        return TreeLosses.Between(Read(before), Read(after));
    }

    [Fact]
    public void AnAdditionIsNoLoss() =>
        Assert.Empty(Between(Held, Held.ReplaceLineEndings("\n").Replace("3 PAGE p. 1", "3 PAGE p. 1\n2 PLAC Salem\n1 OCCU Weaver")));

    [Fact]
    public void ACorrectedValueShowsBothAndItsCitationStays()
    {
        var loss = Assert.Single(Between(Held, Held.Replace("2 DATE 1795", "2 DATE 1796")));

        Assert.Equal(("@I1@", "BIRT", "BIRT (DATE 1795)", "BIRT (DATE 1796)"), (loss.Record, loss.Tag, loss.Now, loss.After));
        Assert.Equal(new CitationFate("@S1@", "@S1@, PAGE p. 1", "stays"), Assert.Single(loss.Citations));
    }

    [Fact]
    public void ARemovedFactsCitationIsDeleted()
    {
        string after = Held.ReplaceLineEndings("\n").Replace("1 BIRT\n2 DATE 1795\n2 SOUR @S1@\n3 PAGE p. 1\n", "");

        var loss = Assert.Single(Between(Held, after));

        Assert.Null(loss.After);
        Assert.Equal("deleted", Assert.Single(loss.Citations).Fate);
    }

    [Fact]
    public void ACitationMovedElsewhereNamesWhere()
    {
        string after = Held.ReplaceLineEndings("\n").Replace("2 SOUR @S1@\n3 PAGE p. 1\n", "")
            .Replace("1 FAMS @F1@", "1 DEAT\n2 SOUR @S1@\n3 PAGE p. 1\n1 FAMS @F1@");

        var citation = Assert.Single(Assert.Single(Between(Held, after)).Citations);

        Assert.Equal("also on DEAT of @I1@", citation.Fate);
    }

    [Fact]
    public void ARemovedLinkIsNotPairedWithAnother()
    {
        var loss = Assert.Single(Between(Held, Held.Replace("1 FAMS @F1@", "1 FAMS @F2@")));

        Assert.Equal(("FAMS @F1@", null), (loss.Now, loss.After));
        Assert.Equal(["@F1@"], loss.Pointers);
    }

    [Fact]
    public void ADeletedRecordLosesEveryStructure() =>
        Assert.Equal(["NAME", "BIRT", "FAMS"], Between(Held, "0 @S1@ SOUR\n1 TITL Town register").Select(l => l.Tag));

    [Fact]
    public void AMergeListsTheMergedRecord_AndNothingTheSurvivorCarries()
    {
        string tree = string.Join("\n",
            "0 HEAD", "1 GEDC", "2 VERS 7.0",
            "0 @I1@ INDI", "1 NAME Ada /Vale/", "1 BIRT", "2 DATE 1800", "2 SOUR @S1@", "3 PAGE 1",
            "0 @I2@ INDI", "1 NAME Ada /Vale/", "1 BIRT", "2 DATE 1800", "2 SOUR @S1@", "3 PAGE 2", "1 OCCU Weaver", "1 FAMC @F1@",
            "0 @F1@ FAM", "1 CHIL @I2@",
            "0 @S1@ SOUR", "1 TITL Register",
            "0 TRLR", "");
        var changeset = Changeset.Parse("""{ "items": [ { "item": 1, "ops": [ { "op": "mergePerson", "survivor": "@I1@", "duplicate": "@I2@" } ] } ] }""");
        var run = ChangesetApplier.Run(System.Text.Encoding.UTF8.GetBytes(tree), changeset, [1], dryRun: true);
        Assert.True(run.Success, string.Join("; ", run.Errors));

        var loss = Assert.Single(TreeLosses.Of(run));

        Assert.Equal(("@I2@", "INDI", "merged into @I1@"), (loss.Record, loss.Tag, loss.After));
    }
}
