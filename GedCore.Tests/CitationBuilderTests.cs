using System.Text.Json;
using GedCore.Drafting;
using static GedCore.Tests.DraftTestSupport;
using static GedCore.Tests.RelationDraftFixtures;

namespace GedCore.Tests;

/// <summary>
/// CitationBuilder, driven through ChangesetDrafter: every claim of an item that cites one source, page and grade becomes
/// one citation, with the extracts it quotes merged into one dataText.
/// </summary>
public class CitationBuilderTests
{
    // A relationship op cites the family record; any other op cites what it writes.
    static JsonElement Citations(JsonElement op) =>
        op.TryGetProperty("familyCitations", out var family) ? family : op.GetProperty("citations");

    [Fact]
    public void TheLocator_IsCopiedVerbatimIntoThePage()
    {
        string locator = "Memorial #108658590, Knox Lutheran Cemetery, Knox, Benson County, North Dakota (created by contributor 'High Plains')";

        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", Memorial(locator), "x", [Fact("DEAT", "26 MAR 2013", null, 2)])]);

        Assert.Equal(locator, Ops(result)[0].GetProperty("citations")[0].GetProperty("page").GetString());
    }

    [Fact]
    public void FactsCitingTheSamePageAndGrade_ShareOneMergedDataText()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial(), "DEATH 1 Jan 1900; BURIAL Salem Cemetery; BIRTH 1 Jan 1850", [
                Fact("DEAT", "1 JAN 1900", null, 2, excerpt: "DEATH 1 Jan 1900"),
                Fact("BURI", null, "Salem Cemetery", 2, excerpt: "BURIAL Salem Cemetery")])]);

        var citations = Ops(result).Select(o => o.GetProperty("citations")[0].GetProperty("dataText").GetString()).ToList();
        Assert.Equal(2, citations.Count);
        Assert.All(citations, t => Assert.Equal("DEATH 1 Jan 1900 … BURIAL Salem Cemetery", t));
        Assert.Single(result.Decisions, d => d.Kind == "merged-citation");
    }

    [Fact]
    public void ExtractsOfTwoFindingsCitingOnePage_AreMergedAndTheDecisionNamesBothFindings()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial(), "Died 1 Jan 1900.", [Fact("DEAT", "1 JAN 1900", null, 2)]),
            Finding("F-2", Memorial(), "Buried at Salem Cemetery.", [Fact("BURI", null, "Salem Cemetery", 2)])]);

        Assert.All(Ops(result), o => Assert.Equal("Died 1 Jan 1900. … Buried at Salem Cemetery.",
            o.GetProperty("citations")[0].GetProperty("dataText").GetString()));
        var merged = Assert.Single(result.Decisions, d => d.Kind == "merged-citation");
        Assert.Contains("2 extracts merged into one dataText", merged.Detail);
        Assert.Equal(["F-1", "F-2"], merged.Findings.Order());
    }

    [Fact]
    public void FactsAtDifferentGrades_KeepSeparateCitations()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial(), "DEATH 1 Jan 1900; BURIAL Salem Cemetery; BIRTH 1 Jan 1850", [
                Fact("DEAT", "1 JAN 1900", null, 2, excerpt: "DEATH 1 Jan 1900"),
                Fact("BIRT", "1 JAN 1850", null, 1, excerpt: "BIRTH 1 Jan 1850")])]);

        var vitals = Ops(result).Where(o => o.GetProperty("op").GetString() == "createOrUpdateVital").ToList();
        Assert.Equal(["DEATH 1 Jan 1900", "BIRTH 1 Jan 1850"],
            vitals.Select(v => v.GetProperty("citations")[0].GetProperty("dataText").GetString()));
    }

    [Fact]
    public void ARelationExcerpt_NarrowsTheCitationsDataText()
    {
        var finding = PeopleFinding([Person("@NewI1@", "Mary /Test/", "F")], [Spouse("@I1@", "@NewI1@", "@NewF1@") with { Excerpt = "Mary 35" }]);

        var citation = Ops(new ChangesetDrafter(new FakeLookup()).Draft([finding]))[0].GetProperty("familyCitations")[0];

        Assert.Equal("Mary 35", citation.GetProperty("dataText").GetString());
    }

    [Fact]
    public void ARelationAndAFactSharingAnExcerpt_ProduceNoMergedOverQuote()
    {
        var finding = PeopleFinding(
            [Person("@NewI1@", "Mary /Test/", "F")],
            [Spouse("@I1@", "@NewI1@", "@NewF1@") with { Excerpt = "Mary 35" }],
            [RecordFact("@NewI1@", "BIRT", "1807", "Maine") with { Excerpt = "Mary 35" }]);

        var ops = Ops(new ChangesetDrafter(new FakeLookup()).Draft([finding]));

        Assert.All(ops, o => Assert.Equal("Mary 35", Citations(o)[0].GetProperty("dataText").GetString()));
    }
}
