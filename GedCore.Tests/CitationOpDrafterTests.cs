using System.Text;
using System.Text.Json;
using GedCore.Apply;
using GedCore.Drafting;
using static GedCore.Tests.HeldCitationFixtures;

namespace GedCore.Tests;

/// <summary>
/// CitationOpDrafter, driven through ChangesetDrafter: the citation ops that add evidence to facts the record holds
/// (cite-only and comment-only facts).
/// </summary>
public class CitationOpDrafterTests
{
    sealed class FakeLookup : IDraftLookup
    {
        public IReadOnlyList<ExistingFact> FactsOn(string record, string tag) => [];
        public IReadOnlyList<string> NotesOn(string record) => [];
        public string? FindSource(string title, string? author) => null;
        public string? PersonName(string xref) => null;
    }

    const string Document = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Hiram /Test/
        1 SEX M
        1 DEAT
        2 DATE 1873
        2 SOUR @S1@
        3 PAGE old page
        0 @S1@ SOUR
        1 TITL Memorial Index
        0 TRLR
        """;

    static DraftSource Source(string name, string locator, string cls = "original", string info = "primary") =>
        new(name, null, null, locator, null, cls, info);

    static DraftFinding Finding(
        string id, DraftSource source, string extract, IReadOnlyList<DraftFact>? facts = null, string xref = "@I1@") =>
        new(id, source, extract, new DraftTarget(xref, "enrich", null), facts ?? []);

    static DraftFact Fact(string tag, string? date, string? place, int quay = 2) =>
        new("@I1@", tag, date, place, quay, null, null, null);

    static JsonElement[] Ops(DraftResult result) =>
        [.. JsonDocument.Parse(result.Changeset!.ToJsonString()).RootElement
            .GetProperty("items").EnumerateArray().SelectMany(i => i.GetProperty("ops").EnumerateArray())];

    static ApplyResult DryRun(DraftResult result) =>
        ChangesetApplier.Run(Encoding.UTF8.GetBytes(Document), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: true);

    static DraftResult Draft(params DraftFinding[] findings) => new ChangesetDrafter(new FakeLookup()).Draft(findings);

    static void AssertApplies(DraftResult result)
    {
        Assert.True(result.Success, string.Join("; ", result.Errors));
        var applied = DryRun(result);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
    }

    // ---- citations of facts the record holds ----

    [Fact]
    public void ACiteOnlyFact_BecomesACitationOpOnTheExistingFact()
    {
        var finding = Finding("F-1", Source("Find a Grave", "memorial 1"), "DEATH 1873",
            [Fact("DEAT", null, null, quay: 1) with { CiteOnly = true }]);

        var result = Draft(finding);

        var op = Ops(result)[0];
        Assert.Equal("createOrUpdateCitation", op.GetProperty("op").GetString());
        Assert.Equal("DEAT", op.GetProperty("fact").GetString());
        Assert.False(op.TryGetProperty("match", out _));
        Assert.Equal("memorial 1", op.GetProperty("citations")[0].GetProperty("page").GetString());
        AssertApplies(result);
    }

    [Fact]
    public void ACiteOnlyFactsCommentary_IsWrittenAsTheCitationsNoteOnTheExistingFact()
    {
        var finding = Finding("F-1", Source("Find a Grave", "memorial 1"), "DEATH 1873",
            [Fact("DEAT", null, null, quay: 1) with { CiteOnly = true, Commentary = "The stone gives the year only." }]);

        var result = Draft(finding);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(Document), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        var death = Ged70.Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I1@"].FirstChild("DEAT")!;
        var cited = death.ChildrenByTag("SOUR").Single(s => s.FirstChild("PAGE")?.Value == "memorial 1");
        Assert.Equal("The stone gives the year only.", cited.FirstChild("NOTE")!.FullValue());
    }

    [Fact]
    public void CiteOnlyFactsOnOneInstance_ShareOneOpAndTheDateSelectsTheInstance()
    {
        var first = Finding("F-1", Source("Find a Grave", "memorial 1"), "a", [Fact("DEAT", "1873", null, quay: 1) with { CiteOnly = true }]);
        var second = Finding("F-2", Source("Register", "p. 2"), "b", [Fact("DEAT", "1873", null) with { CiteOnly = true }]);

        var result = Draft(first, second);

        var op = Assert.Single(Ops(result), o => o.GetProperty("op").GetString() == "createOrUpdateCitation");
        Assert.Equal("1873", op.GetProperty("match").GetProperty("date").GetString());
        Assert.Equal(2, op.GetProperty("citations").GetArrayLength());
        AssertApplies(result);
    }

    [Fact]
    public void WithoutALocator_ACiteOnlyFactUpdatesTheHeldCitationThatHasNoPage()
    {
        var result = DraftAgainstHeldCitations(HeldCitationFinding(
            "@S2@", null, CiteOnlyFact("BIRT", "1 JUN 1800", "The town clerk copied the entry from the family record.")));

        Assert.False(SingleOp(result).GetProperty("citations")[0].TryGetProperty("page", out _));
        var cited = Assert.Single(AppliedFact(result, "BIRT").ChildrenByTag("SOUR"));
        Assert.Null(cited.FirstChild("PAGE"));
        Assert.Equal("The town clerk copied the entry from the family record.", cited.FirstChild("NOTE")!.FullValue());
    }

    // ---- comments citing no source ----

    [Fact]
    public void ACommentaryOnlyFact_AddsACommentCitingNoSourceToTheHeldFact_AndCitesNothingOfTheFinding()
    {
        var comment = new DraftFact("@I1@", "DEAT", "1873", null, 0, null, null, null)
        {
            CommentaryOnly = true, Commentary = "No death record survives; the year is from his gravestone.",
        };

        var result = DraftAgainstHeldCitations(HeldCitationFinding(null, "entry 12", comment));

        var op = SingleOp(result);
        Assert.Equal("1873", op.GetProperty("match").GetProperty("date").GetString());
        var citation = Assert.Single(op.GetProperty("citations").EnumerateArray());
        Assert.Equal(DraftReferences.Void, citation.GetProperty("source").GetString());
        Assert.DoesNotContain(result.Decisions, d => d.Kind is DraftDecisionKinds.ReusedSource or DraftDecisionKinds.MintedSource);
        var death = AppliedFact(result, "DEAT");
        Assert.Equal(["@S1@", DraftReferences.Void], death.ChildrenByTag("SOUR").Select(s => s.Value));
        Assert.Equal("No death record survives; the year is from his gravestone.", death.ChildrenByTag("SOUR").Last().FirstChild("NOTE")!.FullValue());
    }
}
