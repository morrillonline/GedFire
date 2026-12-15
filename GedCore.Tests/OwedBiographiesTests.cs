using GedCore.Drafting;

namespace GedCore.Tests;

public class OwedBiographiesTests
{
    sealed class Tree : IPersonNames, IRecordHistory
    {
        public string? PersonName(string xref) => xref == "@I1@" ? "Gladys /Giedd/" : null;
        public IReadOnlyList<ExistingFact> FactsOn(string record, string tag) => [];
        public IReadOnlyList<string> NotesOn(string record) => record == "@I1@" ? ["She kept the mill."] : [];
    }

    static readonly DraftSource Source = new("Fictional Rugby History", "A. Writer", null, "p. 41", null, "authored", "secondary");

    static DraftFinding Finding(string id, string target, bool biography = true, bool claims = false) =>
        new(id, Source, $"extract of {id}", new DraftTarget(target, "Biography", null),
            claims ? [new DraftFact(target, "OCCU", "1900", null, 1, null, null, null, "postmistress")] : [])
        {
            Purpose = biography ? DraftFinding.BiographyPurpose : null,
        };

    static DraftNote NoteCiting(string record, params string[] findings) =>
        new(record, "She kept the post office.") { Cites = [.. findings.Select(f => new DraftCite(f, 1, null))] };

    [Fact]
    public void ABiographyFindingNoNoteCites_IsOwed_AndOneANoteCites_OrThatDeclaresNoPurpose_IsNot()
    {
        var owed = OwedBiographies.Of(
            [Finding("F-1", "@I1@"), Finding("F-2", "@I1@"), Finding("F-3", "@I2@", biography: false), Finding("F-4", "@I2@")],
            [NoteCiting("@I1@", "F-2")]);

        Assert.Equal(["@I1@", "@I2@"], owed.Records);
        Assert.Equal(["F-1"], owed.Decision("@I1@", new Tree())!.Findings);
        Assert.Equal(["F-4"], owed.Decision("@I2@", new Tree())!.Findings);
        Assert.Null(owed.Decision("@I3@", new Tree()));
    }

    [Fact]
    public void TheDecision_IsOpen_AndNamesThePersonAndWhatToDo()
    {
        var decision = OwedBiographies.Of([Finding("F-1", "@I1@"), Finding("F-2", "@I1@")], []).Decision("@I1@", new Tree())!;

        Assert.Equal(DraftDecisionKinds.Open, decision.Kind);
        Assert.Equal(
            "biography owed: no note cites 2 biography findings on Gladys Giedd (@I1@), so the facts are drafted without the biography; " +
            "write the notes from the brief and draft again with them", decision.Detail);
    }

    [Fact]
    public void TheBrief_GivesWhatEachOwedFindingRecords_AndTheNotesTheTreeHolds()
    {
        var tree = new Tree();

        var brief = OwedBiographies.Of([Finding("F-1", "@I1@", claims: true), Finding("F-2", "@I2@")], []).Brief("@I1@", tree, tree)!;

        Assert.Equal(("@I1@", "Gladys Giedd"), (brief.Record, brief.Name));
        Assert.Equal(["She kept the mill."], brief.HeldNotes);
        var finding = Assert.Single(brief.Findings)!;
        Assert.Equal("F-1", finding["id"]!.GetValue<string>());
        Assert.Equal("extract of F-1", finding["extract"]!.GetValue<string>());
        Assert.Equal("p. 41", finding["source"]!["locator"]!.GetValue<string>());
        Assert.Equal("postmistress", Assert.Single(finding["claims"]!.AsArray())!["value"]!.GetValue<string>());
    }

    [Fact]
    public void WithoutItsBiography_AFindingIsDraftedForItsFactsAlone_AndOneThatAssertsNothingIsLeftOut()
    {
        var drafted = OwedBiographies.WithoutBiography(
            [Finding("F-1", "@I1@", claims: true), Finding("F-2", "@I1@"), Finding("F-3", "@I1@"), Finding("F-4", "@I1@", biography: false, claims: true)],
            [NoteCiting("@I1@", "F-3")]);

        Assert.Equal(["F-1", "F-3", "F-4"], drafted.Select(f => f.Id));
        Assert.Equal([false, true, false], drafted.Select(f => f.IsForBiography));
    }
}
