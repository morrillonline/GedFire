using System.Text;
using System.Text.Json;
using GedCore.Apply;
using GedCore.Drafting;
using static GedCore.Tests.HeldCitationFixtures;

namespace GedCore.Tests;

/// <summary>
/// CitationOpDrafter, driven through ChangesetDrafter: the citation ops that add evidence to facts the record holds
/// (cite-only and comment-only facts) and the createOrUpdateNote ops with their citations.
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
        1 NOTE Old note text.
        0 @S1@ SOUR
        1 TITL Memorial Index
        0 TRLR
        """;

    static DraftSource Source(string name, string locator, string cls = "original", string info = "primary") =>
        new(name, null, null, locator, null, cls, info);

    static DraftFinding Finding(
        string id, DraftSource source, string extract, IReadOnlyList<DraftFact>? facts = null, IReadOnlyList<DraftNote>? notes = null,
        string xref = "@I1@") =>
        new(id, source, extract, new DraftTarget(xref, "enrich", null), facts ?? [], notes ?? []);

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

    // ---- notes ----

    [Fact]
    public void ABiographyNoteWithNoCites_IsRefused_AndPassesOnceCited()
    {
        DraftFinding With(IReadOnlyList<DraftCite> cites) => Finding("F-1", Source("Register", "p. 2"), "Hiram, farmer.",
            notes: [new DraftNote("@I1@", "Hiram farmed.") { Purpose = CreateOrUpdateNoteOp.BiographyPurpose, Cites = cites }]);

        Assert.Equal("findings[0].notes[0] is a biography note with no cites; a biography note cites the findings that support it.",
            Assert.Single(Draft(With([])).Errors));
        AssertApplies(Draft(With([new DraftCite(null, 1, null)])));
    }

    [Fact]
    public void ANoteCitingTwoFindings_CarriesBothCitationsAtTheirOwnGrades()
    {
        var obituary = Finding("F-1", Source("Obituaries", "Star obituary"), "Hiram died 1873.", [Fact("BIRT", "1800", null, quay: 1)]);
        var register = Finding("F-2", Source("Register", "Register p. 2"), "Hiram, born 1800.",
            notes: [new DraftNote("@I1@", "He appears in two sources.") { Cites = [new DraftCite("F-1", 1, null), new DraftCite(null, 2, null)] }]);

        var result = Draft(obituary, register);

        var note = Ops(result).Single(o => o.TryGetProperty("text", out var text) && text.GetString() == "He appears in two sources.");
        var cites = note.GetProperty("citations").EnumerateArray().ToList();
        Assert.Equal(["Star obituary", "Register p. 2"], cites.Select(c => c.GetProperty("page").GetString()));
        Assert.Equal([1, 2], cites.Select(c => c.GetProperty("quay").GetInt32()));
        Assert.All(cites, c => Assert.False(c.TryGetProperty("dataText", out _)));
        AssertApplies(result);
    }

    [Fact]
    public void ABiographyNote_CompilesToABiographyNoteOpThatEarnsItsCitation()
    {
        var pension = Finding("F-1", Source("Pension Files", "File 4471"), "Hiram served in the 3rd Maine.",
            notes: [new DraftNote("@I1@", "Hiram served in the 3rd Maine Infantry.") { Purpose = "biography", Cites = [new DraftCite(null, 2, null)] }]);

        var result = Draft(pension);

        var note = Ops(result).Single(o => o.GetProperty("op").GetString() == "createOrUpdateNote");
        Assert.Equal("biography", note.GetProperty("purpose").GetString());
        var applied = DryRun(result);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        Assert.Equal("File 4471", Assert.Single(Assert.Single(applied.Changes.Biographies).NewCitations).Page);
    }

    [Fact]
    public void ABiographyNotesCitationCommentary_IsWrittenUnderThatCitation()
    {
        var pension = Finding("F-1", Source("Pension Files", "File 4471"), "Hiram served in the 3rd Maine.",
            notes: [new DraftNote("@I1@", "Hiram served in the 3rd Maine Infantry.")
            {
                Purpose = "biography",
                Cites = [new DraftCite(null, 2, null, "His declaration gives the regiment; the muster roll is not indexed.")],
            }]);

        var result = Draft(pension);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(Document), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        var note = Ged70.Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I1@"].ChildrenByTag("NOTE")
            .Single(n => n.FullValue() == "Hiram served in the 3rd Maine Infantry.");
        Assert.Equal("His declaration gives the regiment; the muster roll is not indexed.",
            Assert.Single(note.ChildrenByTag("SOUR")).FirstChild("NOTE")!.FullValue());
    }

    [Fact]
    public void ANoteCitingOneFinding_UsesTheCitationsArray()
    {
        var finding = Finding("F-1", Source("Register", "Register p. 2"), "Hiram, narrower. Hiram.",
            notes: [new DraftNote("@I1@", "A cited note.") { Cites = [new DraftCite(null, 2, "Hiram, narrower.")] }]);

        var note = Ops(Draft(finding))[0];

        var citation = Assert.Single(note.GetProperty("citations").EnumerateArray());
        Assert.Equal(2, citation.GetProperty("quay").GetInt32());
        Assert.False(citation.TryGetProperty("dataText", out _));
        Assert.False(note.TryGetProperty("citation", out _));
    }

    [Fact]
    public void ANoteMatch_RewritesTheExistingNote()
    {
        var finding = Finding("F-1", Source("Register", "p. 2"), "x",
            notes: [new DraftNote("@I1@", "New note text.") { Match = "Old note text." }]);

        var result = Draft(finding);

        Assert.Equal("Old note text.", Ops(result)[0].GetProperty("note").GetString());
        AssertApplies(result);
    }

    [Fact]
    public void ANoteCitingAFindingAboutAnotherPerson_IsDraftedAsACitationOfItsRecordOnly()
    {
        var marriage = Finding("F-2", Source("Marriage Returns", "Return 88"), "Hiram Test married Ada Vale, 1842.",
            [Fact("BIRT", "1800", null) with { Record = "@I2@" }], xref: "@I2@");
        var finding = Finding("F-1", Source("Register", "p. 2"), "x",
            notes: [new DraftNote("@I1@", "His marriage return gives a later age.") { Cites = [new DraftCite("F-2", 2, null)] }]);

        var result = new ChangesetDrafter(new FakeLookup()).Draft([finding], cited: [marriage]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var note = Assert.Single(Ops(result));
        Assert.Equal("createOrUpdateNote", note.GetProperty("op").GetString());
        var citation = Assert.Single(note.GetProperty("citations").EnumerateArray());
        Assert.Equal("Return 88", citation.GetProperty("page").GetString());
        Assert.False(citation.TryGetProperty("dataText", out _));
        Assert.Equal(["F-2"], note.GetProperty("findings").EnumerateArray().Select(f => f.GetString()));
        var table = JsonDocument.Parse(result.Changeset!.ToJsonString()).RootElement.GetProperty("findings").EnumerateArray().ToList();
        var cited = Assert.Single(table, f => f.GetProperty("id").GetString() == "F-2");
        Assert.False(cited.TryGetProperty("item", out _));
        Assert.False(cited.TryGetProperty("claims", out _));
        Assert.Empty(Changeset.Read(result.Changeset!.ToJsonString()).Errors);
        using var document = JsonDocument.Parse(result.Changeset!.ToJsonString());
        Assert.True(SchemaCatalogTests.Compile(GedFire.Schemas.SchemaCatalog.Changeset).Evaluate(document.RootElement).IsValid);
        AssertApplies(result);
    }

    [Fact]
    public void ANoteCitingAFindingAboutAnotherPersonInTheSameDraft_CitesItAndDraftsItInItsOwnItem()
    {
        var other = Finding("F-2", Source("Register", "p. 3"), "y", [Fact("BIRT", "1800", null) with { Record = "@I2@" }], xref: "@I2@");
        var finding = Finding("F-1", Source("Register", "p. 2"), "x",
            notes: [new DraftNote("@I1@", "N.") { Cites = [new DraftCite("F-2", 2, null)] }]);

        var result = Draft(finding, other);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var items = JsonDocument.Parse(result.Changeset!.ToJsonString()).RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal("p. 3", items[0].GetProperty("ops")[0].GetProperty("citations")[0].GetProperty("page").GetString());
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
