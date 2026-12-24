using GedCore.Drafting;
using static GedCore.Tests.DraftTestSupport;
using static GedCore.Tests.RelationDraftFixtures;

namespace GedCore.Tests;

/// <summary>
/// CitationBuilder, driven through ChangesetDrafter: every claim of an item that cites one source, page and grade becomes
/// one citation, which quotes nothing of the record.
/// </summary>
public class CitationBuilderTests
{
    [Fact]
    public void AFindingsItemUrlAndTitle_AreDraftedOnItsCitation_NotInThePage()
    {
        var source = Memorial("Memorial #1") with { ItemUrl = "https://example.org/1", ItemTitle = "Memorial of Vale" };

        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", source, "x", [Fact("DEAT", "26 MAR 2013", null, 2)])]);

        var citation = Assert.Single(Ops(result)[0].GetProperty("citations").EnumerateArray());
        Assert.Equal(("Memorial #1", "https://example.org/1", "Memorial of Vale"),
            (citation.GetProperty("page").GetString(), citation.GetProperty("url").GetString(), citation.GetProperty("urlTitle").GetString()));
    }

    [Fact]
    public void TheLocator_IsCopiedVerbatimIntoThePage()
    {
        string locator = "Memorial #108658590, Knox Lutheran Cemetery, Knox, Benson County, North Dakota (created by contributor 'High Plains')";

        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", Memorial(locator), "x", [Fact("DEAT", "26 MAR 2013", null, 2)])]);

        Assert.Equal(locator, Ops(result)[0].GetProperty("citations")[0].GetProperty("page").GetString());
    }

    [Fact]
    public void AFindingWithAnExtractAndNoExcerpt_DraftsCitationsThatQuoteNothing()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", Memorial(), "Died 1 Jan 1900 at Salem, aged 50 years.", [Fact("DEAT", "1 JAN 1900", "Salem", 2)])]);

        var citation = Assert.Single(Ops(result)[0].GetProperty("citations").EnumerateArray());
        Assert.Equal(["source", "page", "quay", "findings"], citation.EnumerateObject().Select(p => p.Name));
        Assert.Equal(2, citation.GetProperty("quay").GetInt32());
    }

    [Fact]
    public void AFactsCommentary_IsDraftedOnItsCitation_StillWithoutAQuotation()
    {
        var fact = Fact("DEAT", "1 JAN 1900", null, 2) with { Commentary = "The stone gives his age, not his birth." };

        var result = new ChangesetDrafter(new FakeLookup()).Draft([Finding("F-1", Memorial(), "Died 1 Jan 1900.", [fact])]);

        var citation = Assert.Single(Ops(result)[0].GetProperty("citations").EnumerateArray());
        Assert.Equal("The stone gives his age, not his birth.", citation.GetProperty("commentary").GetString());
        Assert.False(citation.TryGetProperty("dataText", out _));
    }

    [Fact]
    public void TwoFindingsCitingOnePageAtOneGrade_ShareOneCitationNamingBothAndMergeNothing()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial(), "Died 1 Jan 1900.", [Fact("DEAT", "1 JAN 1900", null, 2)]),
            Finding("F-2", Memorial(), "Buried at Salem Cemetery.", [Fact("BURI", null, "Salem Cemetery", 2)])]);

        Assert.All(Ops(result), o => Assert.Equal(["F-1", "F-2"],
            o.GetProperty("citations")[0].GetProperty("findings").EnumerateArray().Select(f => f.GetString())));
        Assert.DoesNotContain(result.Decisions, d => d.Kind == DraftDecisionKinds.MergedCitation);
    }

    [Fact]
    public void FactsAtDifferentGrades_KeepSeparateCitations()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial(), "DEATH 1 Jan 1900; BURIAL Salem Cemetery; BIRTH 1 Jan 1850", [
                Fact("DEAT", "1 JAN 1900", null, 2, excerpt: "DEATH 1 Jan 1900"),
                Fact("BIRT", "1 JAN 1850", null, 1, excerpt: "BIRTH 1 Jan 1850")])]);

        var vitals = Ops(result).Where(o => o.GetProperty("op").GetString() == "createOrUpdateVital").ToList();
        Assert.Equal([2, 1], vitals.Select(v => v.GetProperty("citations")[0].GetProperty("quay").GetInt32()));
    }

    [Fact]
    public void ARelationExcerpt_IsNotCopiedIntoTheFamilyCitation()
    {
        var finding = PeopleFinding([Person("@NewI1@", "Mary /Test/", "F")], [Spouse("@I1@", "@NewI1@", "@NewF1@") with { Excerpt = "Mary 35" }]);

        var citation = Ops(new ChangesetDrafter(new FakeLookup()).Draft([finding]))[0].GetProperty("familyCitations")[0];

        Assert.False(citation.TryGetProperty("dataText", out _));
    }
}