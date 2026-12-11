using System.Text;
using GedCore.Apply;
using GedCore.Drafting;
using static GedCore.Tests.DraftTestSupport;
using static GedCore.Tests.RelationDraftFixtures;

namespace GedCore.Tests;

/// <summary>
/// ItemDrafter, driven through ChangesetDrafter: findings aimed at one target become one numbered item, whose ops are
/// ordered so each can be applied (sex corrections, links, removals, withdrawals, vitals, citations, notes) and whose
/// people declare the new people its ops name.
/// </summary>
public class ItemDrafterTests
{
    // ---- items and their targets ----

    [Fact]
    public void FindingsForTheSameTarget_BecomeOneItem_AndOthersGetTheirOwn()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial("Memorial #1"), "x", [Fact("DEAT", "1900", null, 2)], xref: "@I1@"),
            Finding("F-2", Memorial("Memorial #2"), "y", [Fact("BURI", null, "Salem", 2)], xref: "@I1@"),
            Finding("F-3", Memorial("Memorial #3"), "z", [Fact("DEAT", "1901", null, 2, "@I2@")], xref: "@I2@", name: null)]);

        var items = ChangesetOf(result).GetProperty("items");
        Assert.Equal(2, items.GetArrayLength());
        Assert.Equal(1, items[0].GetProperty("item").GetInt32());
        Assert.Equal(2, items[1].GetProperty("item").GetInt32());
        Assert.Equal("@I1@ enrich-death", items[0].GetProperty("target").GetString());
    }

    [Fact]
    public void TheTarget_IsLabelledWithItsXrefNameAndCard()
    {
        var lookup = new FakeLookup(names: new() { ["@I1@"] = "Albert Beattie" });

        var result = new ChangesetDrafter(lookup).Draft(
            [Finding("F-1", Memorial(), "x", [Fact("DEAT", "1900", null, 2)], name: "Albert Beattie")]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Equal("@I1@ Albert Beattie enrich-death", ChangesetOf(result).GetProperty("items")[0].GetProperty("target").GetString());
    }

    [Fact]
    public void AnItemThatCreatesNoPeople_DeclaresNone()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([Finding("F-1", Memorial(), "x", [Fact("DEAT", "1900", null, 2)])]);

        Assert.False(ChangesetOf(result).GetProperty("items")[0].TryGetProperty("people", out _));
    }

    [Fact]
    public void ANewPerson_IsDeclaredOnceInTheItemsPeopleAndNamedByXref()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([PeopleFinding(
            [Person("@NewI1@", "Mary /Test/", "F"), Person("@NewI2@", "Ann /Test/")],
            [Spouse("@I1@", "@NewI1@", "@NewF1@"), Child("@NewF1@", "@NewI2@", husb: "@I1@", wife: "@NewI1@")])]);

        var item = ChangesetOf(result).GetProperty("items")[0];
        var people = item.GetProperty("people").EnumerateArray().ToList();
        Assert.Equal(["@NewI1@", "@NewI2@"], people.Select(p => p.GetProperty("xref").GetString()));
        Assert.Equal("Mary /Test/", people[0].GetProperty("name").GetString());
        Assert.Equal("F", people[0].GetProperty("sex").GetString());
        Assert.Equal("Ann /Test/", people[1].GetProperty("name").GetString());
        Assert.False(people[1].TryGetProperty("sex", out _));
        var ops = Ops(result);
        Assert.Equal("@NewI1@", ops[0].GetProperty("spouse").GetString());
        Assert.Equal("@NewI2@", ops[1].GetProperty("child").GetString());
        Assert.False(ops[1].TryGetProperty("wife", out _));
    }

    // ---- the order of an item's ops ----

    [Fact]
    public void ASexCorrection_PrecedesRelationshipsThatNeedTheCorrectedValue()
    {
        var finding = PeopleFinding(
            [Person("@NewI1@", "Mary /Test/", "F"), Person("@NewI2@", "Ann /Test/")],
            [Spouse("@I1@", "@NewI1@", "@NewF1@"),
             Child("@NewF1@", "@NewI2@", husb: "@I1@", wife: "@NewI1@")],
            [RecordFact("@I1@", "SEX", null, null) with { Value = "M" }]);

        var result = new ChangesetDrafter(new FakeLookup()).Draft([finding]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var applied = ChangesetApplier.Run(
            Encoding.UTF8.GetBytes(LonePerson.Replace("1 SEX M", "1 SEX F")),
            Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: true);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        Assert.Equal("SEX", Ops(result)[0].GetProperty("fact").GetString());
    }

    [Fact]
    public void RelationOps_PrecedeTheFactsAboutThePeopleTheyCreate()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([PeopleFinding(
            [Person("@NewI1@", "Mary /Test/", "F")], [Spouse("@I1@", "@NewI1@", "@NewF1@")],
            [RecordFact("@NewI1@", "BIRT", "1807", "Maine")])]);

        Assert.Equal(["createOrUpdateSpouse", "createOrUpdateVital"], Ops(result).Select(Verb));
    }

    [Fact]
    public void ASexFactOnANewPerson_FollowsTheRelationThatCreatesThem()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([PeopleFinding(
            [Person("@NewI1@", "Mary /Test/", "F")], [Spouse("@I1@", "@NewI1@", "@NewF1@")],
            [RecordFact("@NewI1@", "SEX", null, null) with { Value = "F" }])]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Equal(["createOrUpdateSpouse", "createOrUpdateVital"], Ops(result).Select(Verb));
        var applied = DryRun(result);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
    }

    [Fact]
    public void AMove_JoinsTheNewFamilyBeforeLeavingTheOldOne()
    {
        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(Move("@NewF1@", "@F1@"))]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var ops = Ops(result);
        Assert.Equal(["createOrUpdateChild", "deleteChild"], ops.Select(Verb));
        Assert.Equal("@NewF1@", ops[0].GetProperty("family").GetString());
        Assert.Equal("@F1@", ops[1].GetProperty("family").GetString());
        Assert.Equal("@I4@", ops[1].GetProperty("child").GetString());
    }

    [Fact]
    public void AnItemsOps_FollowTheOrderSexCorrectionLinkVitalNote()
    {
        var finding = PeopleFinding(
            [Person("@NewI1@", "Mary /Test/", "F")], [Spouse("@I1@", "@NewI1@", "@NewF1@")],
            [RecordFact("@I1@", "BIRT", "1800", null), RecordFact("@I1@", "SEX", null, null) with { Value = "M" }]);
        DraftNote note = new("@I1@", "A cited note.") { Cites = [new DraftCite("F-1", 2, null)] };

        var result = new ChangesetDrafter(new FakeLookup()).Draft([finding], notes: [note]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var ops = Ops(result);
        Assert.Equal(["createOrUpdateVital", "createOrUpdateSpouse", "createOrUpdateVital", "createOrUpdateNote"], ops.Select(Verb));
        Assert.Equal(["SEX", "BIRT"], new[] { ops[0], ops[2] }.Select(o => o.GetProperty("fact").GetString()));
    }

    [Fact]
    public void AWithdrawal_PrecedesTheVitalsOfTheItem()
    {
        var lookup = new FakeLookup(facts: new() { ["@I1@|BIRT"] = [Held("ABT 1755")] });
        var finding = Finding("F-1", Memorial(), "x",
            [Fact("DEAT", "1900", null, 2), Fact("BIRT", "ABT 1755", null, 2) with { Withdraw = "she bore children 1735-1739" }]);

        var result = new ChangesetDrafter(lookup).Draft([finding]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Equal(["deleteVital", "createOrUpdateVital"], Ops(result).Select(Verb));
    }
}
