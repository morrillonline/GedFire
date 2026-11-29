using GedCore.Drafting;
using static GedCore.Tests.DraftTestSupport;

namespace GedCore.Tests;

/// <summary>
/// CitationSet, driven through ChangesetDrafter: each op carries its own copy of the citations it cites, with the
/// commentary its facts and cites give them; one source, page and grade is one citation, so its commentaries are joined.
/// </summary>
public class CitationSetTests
{
    static DraftSource Register(string locator) => new("Register", null, null, locator, null, "original", "primary");

    [Fact]
    public void AFactsCommentary_GoesOnItsOwnCitation_AndACitesCommentaryOnTheCitedRecordsCitation()
    {
        var marriage = Finding("F-2", new DraftSource("Marriage Returns", null, null, "Return 88", null, "original", "primary"),
            "Hiram Test, aged 42, married Ada Vale.",
            [Fact("BIRT", "1790", null) with { Record = "@I2@" }], xref: "@I2@");
        var finding = Finding("F-1", Register("p. 2"), "Hiram born 1800.",
            [Fact("BIRT", "ABT 1800", null) with
            {
                Commentary = "The register gives the year only.",
                Cites = [new DraftCite("F-2", 2, "aged 42", "His age at marriage agrees.")],
            }]);

        var result = new ChangesetDrafter(new FakeLookup()).Draft([finding], cited: [marriage]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var citations = Assert.Single(Ops(result)).GetProperty("citations").EnumerateArray().ToList();
        Assert.Equal("The register gives the year only.", citations[0].GetProperty("commentary").GetString());
        Assert.Equal("His age at marriage agrees.", citations[1].GetProperty("commentary").GetString());
        var applied = DryRun(result);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
    }

    [Fact]
    public void AFactWithoutCommentary_DraftsNoCommentary()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", Register("p. 2"), "Hiram born 1800.", [Fact("BIRT", "1800", null)])]);

        Assert.False(Assert.Single(Ops(result)).GetProperty("citations")[0].TryGetProperty("commentary", out _));
    }

    [Fact]
    public void CommentaryTwoFactsGiveOneCitation_IsJoinedOnIt()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial(), "Died 1 Jan 1900.", [Fact("DEAT", "1 JAN 1900", null, 2) with { Commentary = "The stone gives the year only." }]),
            Finding("F-2", Memorial(), "Death 1 Jan 1900.", [Fact("DEAT", "1 JAN 1900", null, 2) with { Commentary = "The index agrees." }])]);

        var citation = Assert.Single(Assert.Single(Ops(result)).GetProperty("citations").EnumerateArray());
        Assert.Equal("The stone gives the year only. The index agrees.", citation.GetProperty("commentary").GetString());
    }
}
