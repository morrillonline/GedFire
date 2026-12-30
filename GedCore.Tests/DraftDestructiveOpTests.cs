using System.Text;
using GedCore.Apply;
using GedCore.Drafting;
using GedCore.Ged70;
using GedFire.Gen;
using GedFire.Mcp;
using static GedCore.Tests.DraftTestSupport;
using static GedCore.Tests.RelationDraftFixtures;

namespace GedCore.Tests;

/// <summary>Drafts that once removed what the tree should keep: an unlinked parent and an added name.</summary>
public class DraftDestructiveOpTests
{
    [Fact]
    public void UnlinkParent_NamesTheHeldParent_SoAReplacementLinkedFirstStays()
    {
        var result = PryceDrafter().Draft(
            [PryceFinding("F-1", new DraftRelation(DraftRelation.UnlinkParent, "@I3@", "", "@F1@", "mother", null, null, 0))]);

        Assert.Equal("@I2@", Ops(result).Single().GetProperty("parent").GetString());
    }

    [Fact]
    public void UnlinkParent_OfARoleTheTreeLeavesEmpty_DraftsNothing()
    {
        var result = PryceDrafter().Draft(
            [PryceFinding("F-1", new DraftRelation(DraftRelation.UnlinkParent, "@I4@", "", null, "mother", null, null, 0))]);

        Assert.DoesNotContain(result.Changeset is null ? [] : Ops(result), o => Verb(o) == "deleteParent");
        Assert.Contains(result.Decisions, d => d.Detail.Contains("holds no single mother of @I4@"));
    }

    [Fact]
    public void ACorrectionOfThePrimaryName_SelectsIt_WhenThePersonHasAnAlternateName()
    {
        const string twoNames = "0 HEAD\n1 GEDC\n2 VERS 7.0\n0 @I1@ INDI\n1 NAME Owen /Pryce/\n1 NAME Owen /Price/\n2 TYPE AKA\n0 TRLR\n";
        var drafter = new ChangesetDrafter(new ModelDraftLookup(ModelBuilder.Build(Ged70Parser.Parse(twoNames))));
        var name = new DraftFact("@I1@", "NAME", null, null, 2, null, null, null, "Owen John /Pryce/");

        var result = drafter.Draft([Finding("F-1", PryceCensus, "Owen John Pryce", [name])]);

        var op = Assert.Single(Ops(result), o => Verb(o) == "createOrUpdateVital");
        Assert.Equal("Owen /Pryce/", op.GetProperty("match").GetProperty("value").GetString());
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(twoNames), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
    }

    [Theory]
    [InlineData("AKA")]
    [InlineData("MARRIED")]
    public void ANameOfAnotherType_IsAdded_AndKeepsThePrimaryName(string type)
    {
        var name = new DraftFact("@I3@", "NAME", null, null, 2, null, null, null, "Owen /Price/")
        {
            Substructures = [new DraftSubstructure("TYPE", type)],
        };

        var result = PryceDrafter().Draft(
            [Finding("F-1", PryceCensus, "Owen Price", [name], xref: "@I3@")]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var op = Assert.Single(Ops(result), o => Verb(o) == "createOrUpdateVital");
        Assert.Equal("add", op.GetProperty("mode").GetString());
        Assert.False(op.TryGetProperty("replacedCitations", out _));
    }
}
