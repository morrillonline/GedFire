using GedFire.Match;

namespace GedCore.Tests;

public class RecordAnchorsTests
{
    static RecordKinMatch Kin(string relation, string recordName, string treeXref, string treeName, int recordIndex) =>
        new(relation, recordName, treeXref, treeName) { RecordIndex = recordIndex };

    static Func<int, string?> Chosen(params string?[] xrefs) => i => xrefs[i];

    [Fact]
    public void EachRelativeMatchedToTheCandidatesOwn_IsAnA1_AndTwoOfThemAnA2()
    {
        var anchors = RecordAnchors.For(
            [Kin("spouse", "Mary", "@I2@", "Mary Ashworth", 1), Kin("child", "Thomas", "@I3@", "Thomas Ashworth", 2)],
            Chosen("@I1@", "@I2@", "@I3@"));

        Assert.Equal(
            [
                new RecordAnchor("A1", "The record names Mary as spouse; Mary is Mary Ashworth (@I2@), the candidate's spouse in the tree."),
                new RecordAnchor("A1", "The record names Thomas as child; Thomas is Thomas Ashworth (@I3@), the candidate's child in the tree."),
                new RecordAnchor("A2", "The record's household maps onto the candidate's tree family: Mary Ashworth (@I2@), Thomas Ashworth (@I3@)."),
            ],
            anchors);
    }

    [Fact]
    public void ASpouseMatchedToNoOne_IsAnA3()
    {
        var anchors = RecordAnchors.For([Kin("spouse", "Mary", "@I2@", "Mary Ashworth", 1)], Chosen("@I1@", null));

        Assert.Equal(
            [new RecordAnchor("A3", "The record's spouse Mary agrees in name with Mary Ashworth (@I2@), the candidate's spouse in the tree.")],
            anchors);
    }

    [Fact]
    public void NoMatchedKin_GivesNoAnchor() =>
        Assert.Empty(RecordAnchors.For([], Chosen("@I1@")));

    [Fact]
    public void ARelativeMatchedToSomeoneElse_IsNoAnchor() =>
        Assert.Empty(RecordAnchors.For([Kin("spouse", "Mary", "@I3@", "Mary Ashworth", 1)], Chosen("@I1@", "@I2@")));

    [Fact]
    public void TwoSameNamedSons_AreToldApartByTheirRecordIndex()
    {
        var anchors = RecordAnchors.For(
            [Kin("child", "John", "@I5@", "John Ashworth", 1), Kin("child", "John", "@I6@", "John Ashworth", 2)],
            Chosen("@I1@", "@I5@", null));

        Assert.Equal("A1", Assert.Single(anchors).Class);
        Assert.Contains("(@I5@)", anchors[0].Text);
    }
}
