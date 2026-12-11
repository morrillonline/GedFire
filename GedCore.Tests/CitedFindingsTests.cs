using GedCore.Drafting;
using GedFire.Mcp;

namespace GedCore.Tests;

public class CitedFindingsTests
{
    static readonly DraftSource Register = new("Register", null, null, "p. 1", null, "original", "primary");

    static DraftFinding Finding(string id, params string[] factCites) =>
        new(id, Register, "x", new DraftTarget("@I1@", "enrich", null),
            factCites.Length == 0 ? [] : [new DraftFact("@I1@", "BIRT", "1850", null, 1, null, null, null) { Cites = [.. factCites.Select(c => new DraftCite(c, 1, null))] }]);

    [Fact]
    public void OnlyTheFindingsTheFactsCite_AreCited()
    {
        var cited = new CitedFindings(Finding("F-1", "F-2", "F-4"), [Finding("F-2"), Finding("F-3"), Finding("F-2"), Finding("F-4")]);

        Assert.Equal("F-1", cited.Finding.Id);
        Assert.Equal(["F-2", "F-4"], cited.Cited.Select(f => f.Id));
    }

    [Fact]
    public void TheCheckedFindingsErrorsAreRelabelled() =>
        Assert.Equal(
            ["F-1.json (findings[0]).facts[0].cites[0].excerpt is not part of the extract of finding \"F-2\"", "a batch error"],
            CitedFindings.Relabel(["findings[0].facts[0].cites[0].excerpt is not part of the extract of finding \"F-2\"", "a batch error"], "F-1.json (findings[0])"));
}
