using GedCore.Drafting;
using static GedCore.Tests.DraftTestSupport;

namespace GedCore.Tests;

/// <summary>
/// DraftOps, driven through ChangesetDrafter: the shapes every drafted op shares: the findings an op rests on, the
/// citations it carries only when it has some, and how a fact's value reads in a decision.
/// </summary>
public class DraftOpsTests
{
    [Fact]
    public void EachOp_NamesTheFindingsItRestsOn()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial("Memorial #1"), "x", [Fact("DEAT", "1 JAN 1900", "Salem", 2)]),
            Finding("F-2", Memorial("Memorial #2"), "y", [Fact("DEAT", "1 JAN 1900", "Salem", 2), Fact("BURI", null, "Salem Cemetery", 2)])]);

        var byFact = Ops(result).Where(o => o.GetProperty("op").GetString() == "createOrUpdateVital")
            .ToDictionary(o => o.GetProperty("fact").GetString()!, o => o.GetProperty("findings").EnumerateArray().Select(f => f.GetString()));
        Assert.Equal(["F-1", "F-2"], byFact["DEAT"]);
        Assert.Equal(["F-2"], byFact["BURI"]);
    }

    [Fact]
    public void ANoteCitingNothing_CarriesNeitherCitationsNorFindings()
    {
        var finding = Finding("F-1", Memorial(), "x", [Fact("DEAT", "1900", null, 2)], notes: [new DraftNote("@I1@", "A plain note.")]);

        var result = new ChangesetDrafter(new FakeLookup()).Draft([finding]);

        var note = Assert.Single(OpsOf(result, "createOrUpdateNote"));
        Assert.False(note.TryGetProperty("citations", out _));
        Assert.False(note.TryGetProperty("findings", out _));
        var vital = Assert.Single(OpsOf(result, "createOrUpdateVital"));
        Assert.Equal(["F-1"], vital.GetProperty("findings").EnumerateArray().Select(f => f.GetString()));
        Assert.Equal(1, vital.GetProperty("citations").GetArrayLength());
    }

    [Fact]
    public void ConflictingValues_AreDescribedByTheirDateAndPlace_OrPlaceAlone_OrText()
    {
        var dated = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial("Memorial #1"), "x", [Fact("DEAT", "1900", "Salem", 2)]),
            Finding("F-2", Memorial("Memorial #2"), "y", [Fact("DEAT", "1901", "Salem", 2)])]);
        var placed = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial("Memorial #1"), "x", [Fact("DEAT", null, "Salem, Essex", 2)]),
            Finding("F-2", Memorial("Memorial #2"), "y", [Fact("DEAT", null, "Lynn, Essex", 2)])]);
        var named = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial("Memorial #1"), "x", [Text("NAME", "William /Morrill/", 2)]),
            Finding("F-2", Memorial("Memorial #2"), "y", [Text("NAME", "Bob /Morrill/", 2)])]);

        Assert.Contains("1900 at Salem (F-1; QUAY 2); 1901 at Salem (F-2; QUAY 2)", Assert.Single(dated.Decisions, d => d.Kind == "open").Detail);
        Assert.Contains("Salem, Essex (F-1; QUAY 2); Lynn, Essex (F-2; QUAY 2)", Assert.Single(placed.Decisions, d => d.Kind == "open").Detail);
        Assert.Contains("William /Morrill/ (F-1; QUAY 2); Bob /Morrill/ (F-2; QUAY 2)", Assert.Single(named.Decisions, d => d.Kind == "open").Detail);
    }
}
