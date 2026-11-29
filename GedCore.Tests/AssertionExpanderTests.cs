using GedCore.Drafting;
using static GedCore.Tests.DraftTestSupport;
using static GedCore.Tests.HeldCitationFixtures;

namespace GedCore.Tests;

/// <summary>
/// AssertionExpander, driven through ChangesetDrafter: a fact is asserted by its own finding at its grade and by each
/// finding it cites as that finding's own record; a citation without a page may only add to a held one that has none.
/// </summary>
public class AssertionExpanderTests
{
    static DraftSource Source(string name, string locator) => new(name, null, null, locator, null, "original", "primary");

    static DraftResult DraftCitingMarriage(DraftFact birth)
    {
        var marriage = Finding("F-2", Source("Marriage Returns", "Return 88"), "Hiram Test, aged 42, married Ada Vale.",
            [Fact("BIRT", "1790", null) with { Record = "@I2@" }, Fact("DEAT", "1850", null) with { Record = "@I2@" }], xref: "@I2@");
        var finding = Finding("F-1", Source("Register", "p. 2"), "Hiram born 1800.", [birth]);
        return new ChangesetDrafter(new FakeLookup()).Draft([finding], cited: [marriage]);
    }

    [Fact]
    public void AFactCitingAnotherFinding_AddsThatRecordsCitationAndDraftsNothingFromIt()
    {
        var result = DraftCitingMarriage(Fact("BIRT", "ABT 1800", null) with { Cites = [new DraftCite("F-2", 2, "aged 42")] });

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var birth = Assert.Single(Ops(result));
        Assert.Equal("@I1@", birth.GetProperty("record").GetString());
        Assert.Equal(["p. 2", "Return 88"], birth.GetProperty("citations").EnumerateArray().Select(c => c.GetProperty("page").GetString()));
        Assert.Equal("aged 42", birth.GetProperty("citations")[1].GetProperty("dataText").GetString());
        Assert.Equal(["F-1", "F-2"], birth.GetProperty("findings").EnumerateArray().Select(f => f.GetString()));
        var applied = DryRun(result);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
    }

    [Fact]
    public void ACite_IsGradedByTheCiteNotByTheFactThatCitesIt()
    {
        var result = DraftCitingMarriage(Fact("BIRT", "ABT 1800", null, 2) with { Cites = [new DraftCite("F-2", 1, "aged 42")] });

        var citations = Assert.Single(Ops(result)).GetProperty("citations");
        Assert.Equal([2, 1], citations.EnumerateArray().Select(c => c.GetProperty("quay").GetInt32()));
    }

    [Fact]
    public void WithoutALocator_AHeldFactCitingTheSourceOnlyOnAPage_IsRefused() =>
        Assert.Equal(
            "finding \"F-1\" has no locator, but the DEAT on @I1@ it cites holds no citation of @S1@ without a page; a citation without a page only adds to such a citation, so give source.locator.",
            Assert.Single(DraftAgainstHeldCitations(HeldCitationFinding("@S1@", null, CiteOnlyFact("DEAT", "1873"))).Errors));
}
