using System.Text.Json;
using GedCore.Drafting;
using static GedCore.Tests.DraftTestSupport;
using static GedCore.Tests.RelationDraftFixtures;

namespace GedCore.Tests;

/// <summary>
/// RelationOpDrafter, driven through ChangesetDrafter: the links that create new people and families, the removals of
/// existing links, a relation's commentary and its cites of other findings.
/// </summary>
public class RelationOpDrafterTests
{
    static JsonElement[] SuccessfulOps(DraftResult result)
    {
        Assert.True(result.Success, string.Join("; ", result.Errors));
        return Ops(result);
    }

    // ---- links ----

    [Fact]
    public void ANewWifeAndChildren_AreCompiledToOpsTheApplierAccepts()
    {
        var finding = PeopleFinding(
            [Person("@NewI1@", "Mary /Test/", "F"), Person("@NewI2@", "Ann /Test/"), Person("@NewI3@", "John /Test/")],
            [Spouse("@I1@", "@NewI1@", "@NewF1@"),
             Child("@NewF1@", "@NewI2@", husb: "@I1@", wife: "@NewI1@"),
             Child("@NewF1@", "@NewI3@", husb: "@I1@", wife: "@NewI1@")],
            [RecordFact("@NewF1@", "MARR", "1842", null), RecordFact("@NewI2@", "BIRT", "ABT 1842", "Maine", quay: 2)]);

        var result = new ChangesetDrafter(new FakeLookup()).Draft([finding]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var applied = DryRun(result);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
    }

    [Fact]
    public void ARelation_IsCitedWithTheFindingsSourceAtItsOwnQuay()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [PeopleFinding([Person("@NewI1@", "Mary /Test/", "F")], [Spouse("@I1@", "@NewI1@", "@NewF1@", quay: 1)])]);

        var citation = Assert.Single(Ops(result)[0].GetProperty("familyCitations").EnumerateArray());
        Assert.Equal("@NewSource1@", citation.GetProperty("source").GetString());
        Assert.Equal("p. 4, line 9", citation.GetProperty("page").GetString());
        Assert.Equal(1, citation.GetProperty("quay").GetInt32());
    }

    [Fact]
    public void TwoFindingsStatingTheSameLink_ShareOneOpCitingBoth()
    {
        var first = PeopleFinding([Person("@NewI1@", "Mary /Test/", "F")], [Spouse("@I1@", "@NewI1@", "@NewF1@")]);
        var second = PeopleFinding([Person("@NewI1@", "Mary /Test/", "F")], [Spouse("@I1@", "@NewI1@", "@NewF1@", quay: 1)], id: "F-2") with
        {
            Source = new DraftSource("1860 Census", null, null, "p. 9", null, "original", "primary"),
        };

        var ops = Ops(new ChangesetDrafter(new FakeLookup()).Draft([first, second]));

        var op = Assert.Single(ops, o => Verb(o) == "createOrUpdateSpouse");
        Assert.Equal(2, op.GetProperty("familyCitations").GetArrayLength());
    }

    [Fact]
    public void TheFamilySeed_IsGivenOnlyToTheOpThatCreatesTheFamily()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([PeopleFinding(
            [Person("@NewI1@", "Ann /Test/"), Person("@NewI2@", "John /Test/")],
            [Child("@NewF1@", "@NewI1@", husb: "@I1@"), Child("@NewF1@", "@NewI2@", husb: "@I1@")])]);

        var ops = Ops(result);
        Assert.Equal("@I1@", ops[0].GetProperty("husb").GetString());
        Assert.False(ops[1].TryGetProperty("husb", out _));
        Assert.Single(result.Decisions, d => d.Kind == DraftDecisionKinds.DroppedSeed);
        Assert.True(DryRun(result).Success);
    }

    [Fact]
    public void ANewParent_IsCompiledWithItsRole()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([PeopleFinding(
            [Person("@NewI1@", "Obed /Test/", "M")], [Parent("@I1@", "father", "@NewI1@", family: "@NewF1@")])]);

        var op = Ops(result)[0];
        Assert.Equal("createOrUpdateParent", Verb(op));
        Assert.Equal("father", op.GetProperty("role").GetString());
        Assert.Equal("@NewF1@", op.GetProperty("family").GetString());
        Assert.True(DryRun(result).Success);
    }

    [Fact]
    public void NotDuplicateOf_IsPassedToTheSpouseAndChildOps()
    {
        var finding = PeopleFinding(
            [Person("@NewI1@", "Mary /Test/", "F"), Person("@NewI2@", "Ann /Test/")],
            [Spouse("@I1@", "@NewI1@", "@NewF1@") with { NotDuplicateOf = ["@I1@"] },
             Child("@NewF1@", "@NewI2@") with { NotDuplicateOf = ["@I1@"] }]);

        var ops = Ops(new ChangesetDrafter(new FakeLookup()).Draft([finding]));

        Assert.All(ops, o => Assert.Equal("@I1@", o.GetProperty("notDuplicateOf")[0].GetString()));
    }

    [Fact]
    public void TheFatherListedInNotDuplicateOf_IsDrafted()
    {
        var result = new ChangesetDrafter(new RelativeLookup()).Draft([NewFatherFinding("Seth /Morrill/", "@I2@")]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Contains("\"notDuplicateOf\":[\"@I2@\"]", result.Changeset!.ToJsonString());
    }

    // ---- removals and moves ----

    [Fact]
    public void AMove_IsCitedOnTheFamilyTheChildJoins()
    {
        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(Move("@NewF1@", "@F1@"))]);

        var citation = Assert.Single(Ops(result)[0].GetProperty("familyCitations").EnumerateArray());
        Assert.Equal("p. 2", citation.GetProperty("page").GetString());
        Assert.Equal(2, citation.GetProperty("quay").GetInt32());
    }

    [Fact]
    public void AMove_LeavesTheChildInTheNewFamilyOnly()
    {
        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(Move("@NewF1@", "@F1@"))]);

        var applied = ApplyMove(result);

        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        Assert.DoesNotContain("CHIL @I4@", Record(Applied(applied), "@F1@"));
        Assert.DoesNotContain("FAMC @F1@", Record(Applied(applied), "@I4@"));
        Assert.Contains("FAMC @", Record(Applied(applied), "@I4@"));
    }

    [Fact]
    public void AMoveIntoAnExistingFamily_NeedsNoSeed()
    {
        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(Move("@F2@", "@F1@", husb: null, wife: null))]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Equal("@F2@", Ops(result)[0].GetProperty("family").GetString());
    }

    [Fact]
    public void UnlinkChild_IsCompiledToADeleteWithAnUncitedDecision()
    {
        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(UnlinkChild("@F1@"))]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var op = Assert.Single(Ops(result));
        Assert.Equal("deleteChild", Verb(op));
        Assert.False(op.TryGetProperty("citations", out _));
        Assert.Contains(result.Decisions, d => d.Kind == DraftDecisionKinds.Open && d.Detail.Contains("removing @I4@ from @F1@ cites nothing in the tree; confirm the finding's evidence in review"));
        Assert.True(ApplyMove(result).Success);
    }

    [Fact]
    public void UnlinkParent_IsCompiledToADeleteParent()
    {
        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(UnlinkParent("mother"))]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var op = Assert.Single(Ops(result));
        Assert.Equal("deleteParent", Verb(op));
        Assert.Equal("@I4@", op.GetProperty("person").GetString());
        Assert.Equal("mother", op.GetProperty("role").GetString());
        Assert.False(op.TryGetProperty("family", out _));
        var applied = ApplyMove(result);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        Assert.DoesNotContain("WIFE @I2@", Record(Applied(applied), "@F1@"));
    }

    [Fact]
    public void UnlinkParent_NamesTheFamilyWhenGiven()
    {
        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(UnlinkParent("father", "@F1@"))]);

        Assert.Equal("@F1@", Ops(result)[0].GetProperty("family").GetString());
    }

    [Fact]
    public void TheSameRemovalStatedTwice_IsOneOp()
    {
        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(UnlinkChild("@F1@"), UnlinkChild("@F1@"))]);

        Assert.Single(Ops(result));
    }

    [Fact]
    public void OnePageGradedTwoWaysOnAFamily_KeepsBothGradesWhenApplied()
    {
        var finding = PeopleFinding(
            [Person("@NewI1@", "Ann /Test/", "F"), Person("@NewI2@", "Ben /Test/", "M")],
            [Child("@NewF1@", "@NewI1@", husb: "@I1@") with { Excerpt = "daughter Ann" },
             Child("@NewF1@", "@NewI2@", husb: "@I1@") with { Excerpt = "to Ben", Quay = 1 }]) with { Extract = "daughter Ann; to Ben" };

        var result = new ChangesetDrafter(new FakeLookup()).Draft([finding]);
        var grades = SuccessfulOps(result).Select(o => o.GetProperty("familyCitations").EnumerateArray()
            .Select(c => c.GetProperty("quay").GetInt32()).Order());

        Assert.All(grades, g => Assert.Equal([1, finding.Relations[0].Quay], g));
        var applied = DryRun(result);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
    }

    // ---- commentary and cites ----

    [Fact]
    public void AChildRelationsCommentary_IsWrittenOnItsFamilyCitation_AndAppliedAsThatCitationsNote()
    {
        const string Commentary = "The death index reads the father as Watkin; the certificate image shows Walter.";

        var result = PryceDrafter().Draft([PryceFinding("F-1", PryceChild() with { Commentary = Commentary })]);

        var op = Assert.Single(SuccessfulOps(result));
        Assert.Equal("createOrUpdateChild", op.GetProperty("op").GetString());
        Assert.Equal(Commentary, op.GetProperty("familyCitations")[0].GetProperty("commentary").GetString());
        Assert.Equal(Commentary, Assert.Single(AppliedPryceFamily(result).ChildrenByTag("SOUR")).FirstChild("NOTE")!.FullValue());
    }

    [Fact]
    public void ASpouseRelationsCite_AddsTheCitedFindingsCitation_WithItsPageAndCommentary()
    {
        var memorial = new DraftFinding("F-2", new DraftSource("Find a Grave", null, null, "Memorial 77", null, "derivative", "primary"),
            "Edith Pryce, wife of Walter", new DraftTarget("@I2@", "enrich", null), []);
        var spouse = PryceSpouse() with { Cites = [new DraftCite("F-2", 1, null, "Her memorial names him as her husband.")] };

        var result = PryceDrafter().Draft([PryceFinding("F-1", spouse)], cited: [memorial]);

        var op = Assert.Single(SuccessfulOps(result));
        var citations = op.GetProperty("familyCitations").EnumerateArray().ToList();
        Assert.Equal(2, citations.Count);
        Assert.Equal(("Memorial 77", 1, "Her memorial names him as her husband."),
            (citations[1].GetProperty("page").GetString(), citations[1].GetProperty("quay").GetInt32(), citations[1].GetProperty("commentary").GetString()));
        Assert.Equal(["F-1", "F-2"], op.GetProperty("findings").EnumerateArray().Select(f => f.GetString()));
        Assert.Equal(2, AppliedPryceFamily(result).ChildrenByTag("SOUR").Count());
    }

    [Fact]
    public void ACommentaryOnlyRelation_AddsACommentCitingNoSourceToTheFamilyOfTheHeldLink()
    {
        var comment = PryceSpouse(quay: 0) with { CommentaryOnly = true, Commentary = "The census indexes her age as 30; the image reads 50." };

        var result = PryceDrafter().Draft([PryceFinding("F-1", comment)]);

        var op = Assert.Single(SuccessfulOps(result));
        var citation = Assert.Single(op.GetProperty("familyCitations").EnumerateArray());
        Assert.Equal(DraftReferences.Void, citation.GetProperty("source").GetString());
        Assert.DoesNotContain(result.Decisions, d => d.Kind is DraftDecisionKinds.ReusedSource or DraftDecisionKinds.MintedSource);
        var sour = Assert.Single(AppliedPryceFamily(result).ChildrenByTag("SOUR"));
        Assert.True(sour.IsVoidPointer);
        Assert.Equal("The census indexes her age as 30; the image reads 50.", sour.FirstChild("NOTE")!.FullValue());
    }

    [Fact]
    public void CommentaryTwoFindingsGiveOneSourceAndPageOfAFamily_IsJoinedOnEveryCopy()
    {
        var spouse = PryceFinding("F-1", PryceSpouse() with { Commentary = "Her age is indexed as 30." });
        var child = PryceFinding("F-2", PryceChild() with { Commentary = "Owen is listed as a stepson." });

        var result = PryceDrafter().Draft([spouse, child]);

        const string Joined = "Her age is indexed as 30. Owen is listed as a stepson.";
        Assert.All(SuccessfulOps(result), op => Assert.Equal(Joined, op.GetProperty("familyCitations")[0].GetProperty("commentary").GetString()));
        Assert.Equal(Joined, Assert.Single(AppliedPryceFamily(result).ChildrenByTag("SOUR")).FirstChild("NOTE")!.FullValue());
    }

    [Fact]
    public void TheSameRemovalFromTwoFindings_IsOneOpNamingBoth()
    {
        var first = MoveFinding(UnlinkChild("@F1@"));
        var second = first with { Id = "F-2" };

        var result = new ChangesetDrafter(new FamilyLookup()).Draft([first, second]);

        var op = Assert.Single(SuccessfulOps(result));
        Assert.Equal(["F-1", "F-2"], op.GetProperty("findings").EnumerateArray().Select(f => f.GetString()));
        Assert.Single(result.Decisions, d => d.Kind == DraftDecisionKinds.Open && d.Detail.Contains("cites nothing in the tree"));
    }
}
