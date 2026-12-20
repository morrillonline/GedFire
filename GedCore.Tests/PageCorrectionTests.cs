using System.Text;
using System.Text.Json;
using GedCore.Apply;
using GedCore.Drafting;
using GedCore.Ged70;

namespace GedCore.Tests;

/// <summary>A finding's replacesPage, from its reading through the drafted citation entry to the page the changeset rewrites.</summary>
public class PageCorrectionTests
{
    const string Cached = "John head (cached: lake/raw/a.txt) (https://example.org/1)";
    const string Clean = "John head (https://example.org/1)";
    const string MarriageCached = "Marriage (cached: lake/raw/m.txt) (https://example.org/2)";
    const string MarriageClean = "Marriage (https://example.org/2)";
    const string FamilyCached = "Family (cached: lake/raw/f.txt) (https://example.org/3)";
    const string FamilyClean = "Family (https://example.org/3)";
    const string Held = "John born 1800.";
    const string LetterCached = "Letter of 1850 (cached: lake/raw/n.txt)";
    const string LetterClean = "Letter of 1850";
    const string Biography = "John farmed in Testville.";

    const string Document = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME John /Test/
        1 SEX M
        1 BIRT
        2 DATE 1 JUN 1800
        2 SOUR @S1@
        3 PAGE John head (cached: lake/raw/a.txt) (https://example.org/1)
        3 DATA
        4 TEXT John born 1800.
        3 QUAY 2
        3 NOTE The clerk wrote the year only.
        1 NOTE John farmed in Testville.
        2 SOUR @S1@
        3 PAGE Letter of 1850 (cached: lake/raw/n.txt)
        3 QUAY 2
        3 NOTE His son wrote it.
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Mary /Test/
        1 SEX F
        1 FAMS @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 MARR
        2 DATE 1825
        2 SOUR @S1@
        3 PAGE Marriage (cached: lake/raw/m.txt) (https://example.org/2)
        3 DATA
        4 TEXT They married 1825.
        3 QUAY 3
        1 SOUR @S1@
        2 PAGE Family (cached: lake/raw/f.txt) (https://example.org/3)
        2 DATA
        3 TEXT They were a couple.
        2 QUAY 2
        0 @S1@ SOUR
        1 TITL Find a Grave
        0 TRLR
        """;

    sealed class DocumentLookup : IDraftLookup
    {
        public IReadOnlyList<ExistingFact> FactsOn(string record, string tag) => [];
        public IReadOnlyList<string> NotesOn(string record) => record == "@I1@" ? [Biography] : [];
        public string? FindSource(string title, string? author) => title == "Find a Grave" ? "@S1@" : null;
        public string? PersonName(string xref) => xref switch { "@I1@" => "John /Test/", "@I2@" => "Mary /Test/", _ => null };
    }

    static DraftFinding Finding(string id, string? locator, string extract, DraftFact[]? facts = null, DraftRelation[]? relations = null) =>
        new(id, new DraftSource("Find a Grave", null, null, locator, null, "original", "primary"), extract,
            new DraftTarget("@I1@", "enrich", null), facts ?? [])
        {
            Relations = relations ?? [],
        };

    static DraftFact Correction(string record, string tag, string? date, string replaces, int quay = 2) =>
        new(record, tag, date, null, quay, null, null, null) { CiteOnly = true, ReplacesPage = replaces };

    static DraftResult Draft(params DraftFinding[] findings) => new ChangesetDrafter(new DocumentLookup()).Draft(findings);

    static DraftResult DraftNote(string text, DraftCite cite, string? locator = LetterClean) =>
        new ChangesetDrafter(new DocumentLookup()).Draft([], cited: [Finding("F-9", locator, "My father farmed.")],
            notes: [new DraftNote("@I1@", text) { Cites = [cite] }]);

    static DraftCite NoteCorrection(string replaces) => new("F-9", 2, null) { ReplacesPage = replaces };

    static JsonElement[] Ops(DraftResult result) =>
        [.. JsonDocument.Parse(result.Changeset!.ToJsonString()).RootElement
            .GetProperty("items").EnumerateArray().SelectMany(i => i.GetProperty("ops").EnumerateArray())];

    static ApplyResult Run(DraftResult result, string document = Document, bool dryRun = true)
    {
        Assert.True(result.Success, string.Join("; ", result.Errors));
        return ChangesetApplier.Run(Encoding.UTF8.GetBytes(document), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun);
    }

    static GedDocument Reparse(ApplyResult applied)
    {
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        return Ged70Parser.Read(new MemoryStream(applied.OutputBytes!));
    }

    static JsonElement Citation(JsonElement op, string list = "citations") => op.GetProperty(list).EnumerateArray().Single();

    static (string? Page, string? Text, string? Quay, string? Note) Fields(GedRecord citation) =>
        (citation.FirstChild("PAGE")?.Value, citation.FirstChild("DATA")?.FirstChild("TEXT")?.Value,
         citation.FirstChild("QUAY")?.Value, citation.FirstChild("NOTE")?.Value);

    static (IReadOnlyList<string> Errors, IReadOnlyList<DraftFinding> Findings) Read(string json)
    {
        var (findings, errors) = DraftFindingReader.Read(JsonDocument.Parse($"[{json}]").RootElement);
        return (errors, findings);
    }

    static string FindingJson(string source, string fact) => $$"""
        { "id": "F-1", "extract": "John born 1800.", "source": {{source}},
          "target": { "xref": "@I1@" }, "facts": [ {{fact}} ] }
        """;

    const string Locator = """{ "name": "Find a Grave", "locator": "John head (https://example.org/1)", "class": "original", "information": "primary" }""";

    // ---- drafting ----

    [Fact]
    public void ACiteOnlyFactWithReplacesPage_DraftsACitationThatCarriesTheOldAndNewPage()
    {
        var result = Draft(Finding("F-1", Clean, Held, [Correction("@I1@", "BIRT", "1 JUN 1800", Cached)]));

        var op = Assert.Single(Ops(result));
        Assert.Equal("createOrUpdateCitation", op.GetProperty("op").GetString());
        var citation = Citation(op);
        Assert.Equal(Clean, citation.GetProperty("page").GetString());
        Assert.Equal(Cached, citation.GetProperty("replacesPage").GetString());
    }

    [Fact]
    public void ValidatingTheCorrection_ReportsTheOldAndNewPage_AndKeepsTheGradeTextAndCommentary()
    {
        var applied = Run(Draft(Finding("F-1", Clean, Held, [Correction("@I1@", "BIRT", "1 JUN 1800", Cached)])));

        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        Assert.Contains(applied.Log, l => l.Contains($"PAGE '{Cached}' → '{Clean}'"));
        var written = Run(Draft(Finding("F-1", Clean, Held, [Correction("@I1@", "BIRT", "1 JUN 1800", Cached)])), dryRun: false);
        var citation = Reparse(written).ByXref["@I1@"].FirstChild("BIRT")!.ChildrenByTag("SOUR").Single();
        Assert.Equal((Clean, Held, "2", "The clerk wrote the year only."), Fields(citation));
    }

    [Fact]
    public void ACorrectionOnAFamilysMarriage_DraftsAndRewritesThePage()
    {
        var finding = Finding("F-1", MarriageClean, "They married 1825.", [Correction("@F1@", "MARR", "1825", MarriageCached, quay: 3)]);

        var result = Draft(finding);

        var op = Assert.Single(Ops(result));
        Assert.Equal("@F1@", op.GetProperty("record").GetString());
        Assert.Equal(MarriageCached, Citation(op).GetProperty("replacesPage").GetString());
        var citation = Reparse(Run(result, dryRun: false)).ByXref["@F1@"].FirstChild("MARR")!.ChildrenByTag("SOUR").Single();
        Assert.Equal((MarriageClean, "They married 1825.", "3", null), Fields(citation));
    }

    [Fact]
    public void ARelationWithReplacesPage_DraftsAFamilyCitationThatCorrectsTheFamilysPage()
    {
        var relation = new DraftRelation(DraftRelation.Spouse, "@I1@", "@I2@", "@F1@", null, null, null, 2) { ReplacesPage = FamilyCached };
        var result = Draft(Finding("F-1", FamilyClean, "They were a couple.", relations: [relation]));

        var op = Assert.Single(Ops(result));
        Assert.Equal("createOrUpdateSpouse", op.GetProperty("op").GetString());
        var citation = Citation(op, "familyCitations");
        Assert.Equal(FamilyClean, citation.GetProperty("page").GetString());
        Assert.Equal(FamilyCached, citation.GetProperty("replacesPage").GetString());

        var applied = Run(result, dryRun: false);
        Assert.Contains(applied.Log, l => l.Contains($"PAGE '{FamilyCached}' → '{FamilyClean}'"));
        var family = Reparse(applied).ByXref["@F1@"].ChildrenByTag("SOUR").Single();
        Assert.Equal((FamilyClean, "They were a couple.", "2", null), Fields(family));
    }

    [Fact]
    public void CorrectionsOfSeveralPagesOfOneFact_CompileToOneEntryPerPage()
    {
        var first = Finding("F-1", Clean, Held, [Correction("@I1@", "BIRT", "1 JUN 1800", Cached)]);
        var second = Finding("F-2", "Other page", Held, [Correction("@I1@", "BIRT", "1 JUN 1800", "Another held page")]);

        var op = Assert.Single(Ops(Draft(first, second)));

        Assert.Equal([Cached, "Another held page"], op.GetProperty("citations").EnumerateArray().Select(c => c.GetProperty("replacesPage").GetString()));
    }

    [Fact]
    public void TwoFindingsReplacingTheSamePageWithDifferentLocators_AreRefused()
    {
        var first = Finding("F-1", Clean, Held, [Correction("@I1@", "BIRT", "1 JUN 1800", Cached)]);
        var second = Finding("F-2", "A different page", Held, [Correction("@I1@", "BIRT", "1 JUN 1800", Cached)]);

        var result = Draft(first, second);

        var error = Assert.Single(result.Errors);
        Assert.Contains($"both replace page \"{Cached}\"", error);
        Assert.Contains("BIRT on @I1@ 1 JUN 1800", error);
    }

    [Fact]
    public void TwoFindingsReplacingTheSamePageWithTheSameLocator_AreOneCorrection()
    {
        var first = Finding("F-1", Clean, Held, [Correction("@I1@", "BIRT", "1 JUN 1800", Cached)]);
        var second = Finding("F-2", Clean, Held, [Correction("@I1@", "BIRT", "1 JUN 1800", Cached)]);

        Citation(Assert.Single(Ops(Draft(first, second))));
    }

    [Fact]
    public void ReplacesPageWithoutALocator_OrWithTheLocatorItNames_IsRefused()
    {
        var fact = Correction("@I1@", "BIRT", "1 JUN 1800", Cached);

        Assert.Contains("needs source.locator", Assert.Single(Draft(Finding("F-1", null, Held, [fact])).Errors));
        Assert.Contains("source.locator must be the corrected page", Assert.Single(Draft(Finding("F-1", Cached, Held, [fact])).Errors));
    }

    // ---- notes ----

    [Fact]
    public void ANoteCiteWithReplacesPage_CorrectsTheHeldNotesPage_AndKeepsItsGradeAndCommentary()
    {
        var result = DraftNote(Biography, NoteCorrection(LetterCached));

        var op = Assert.Single(Ops(result));
        Assert.Equal("createOrUpdateNote", op.GetProperty("op").GetString());
        Assert.Equal(LetterCached, Citation(op).GetProperty("replacesPage").GetString());
        var applied = Run(result, dryRun: false);
        Assert.Contains(applied.Log, l => l.Contains($"PAGE '{LetterCached}' → '{LetterClean}'"));
        var note = Reparse(applied).ByXref["@I1@"].ChildrenByTag("NOTE").Single();
        Assert.Equal(Biography, note.FullValue());
        Assert.Equal((LetterClean, null, "2", "His son wrote it."), Fields(note.ChildrenByTag("SOUR").Single()));
    }

    [Fact]
    public void ANoteCiteWithReplacesPage_OnANoteTheRecordDoesNotHold_IsRefused()
    {
        var result = DraftNote("John moved west.", NoteCorrection(LetterCached));

        Assert.Contains("notes[0].cites[0].replacesPage corrects a citation of a held note", Assert.Single(result.Errors));
    }

    [Fact]
    public void ANoteCiteReplacingTheCitedFindingsOwnLocator_IsRefused()
    {
        var result = DraftNote(Biography, NoteCorrection(LetterCached), locator: LetterCached);

        Assert.Contains("notes[0].cites[0].replacesPage", Assert.Single(result.Errors));
        Assert.Contains("source.locator must be the corrected page", Assert.Single(result.Errors));
    }

    [Fact]
    public void TheReader_ReadsReplacesPageOnANoteCite_AndRefusesItWithReplace()
    {
        string Entry(string extra) => $$"""
            [{ "record": "@I1@", "text": "{{Biography}}", {{extra}}
               "cites": [{ "finding": "F-9", "quay": 2, "replacesPage": "{{LetterCached}}" }] }]
            """;

        var (notes, errors) = DraftFindingReader.ReadNotes(JsonDocument.Parse(Entry("")).RootElement);
        Assert.Empty(errors);
        Assert.Equal(LetterCached, notes.Single().Cites.Single().ReplacesPage);

        var (_, refused) = DraftFindingReader.ReadNotes(JsonDocument.Parse(Entry("\"replace\": \"John farmed\",")).RootElement);
        Assert.Contains("notes[0].replace drops the note's citations", Assert.Single(refused));
    }

    // ---- applying ----

    [Fact]
    public void ReplacesPageNamingAPageTheFactDoesNotCite_IsRefusedNamingTheFactSourceAndPage()
    {
        var result = Draft(Finding("F-1", Clean, Held, [Correction("@I1@", "BIRT", "1 JUN 1800", "p. 999")]));

        var applied = Run(result);

        Assert.False(applied.Success);
        string error = string.Join("; ", applied.Errors);
        Assert.Contains("createOrUpdateCitation BIRT on @I1@", error);
        Assert.Contains("replacesPage \"p. 999\" names no citation of @S1@", error);
    }

    [Fact]
    public void ReapplyingTheCorrectedChangeset_IsANoOp()
    {
        var result = Draft(Finding("F-1", Clean, Held, [Correction("@I1@", "BIRT", "1 JUN 1800", Cached)]));
        var once = Run(result, dryRun: false);

        var again = Run(result, Encoding.UTF8.GetString(once.OutputBytes!), dryRun: false);

        Assert.True(again.Success, string.Join("; ", again.Errors));
        Assert.Contains(again.Log, l => l.Contains("no-op (already cited identically)"));
        Assert.Null(again.OutputBytes);
    }

    // ---- reading ----

    [Fact]
    public void TheReader_AcceptsReplacesPageOnACiteOnlyFact()
    {
        var (errors, findings) = Read(FindingJson(Locator, $$"""{ "record": "@I1@", "fact": "BIRT", "date": "1 JUN 1800", "quay": 2, "citeOnly": true, "replacesPage": "{{Cached}}" }"""));

        Assert.Empty(errors);
        Assert.Equal(Cached, findings.Single().Facts.Single().ReplacesPage);
    }

    [Theory]
    [InlineData("""{ "record": "@I1@", "fact": "BIRT", "date": "1 JUN 1800", "commentary": "A comment.", "commentaryOnly": true, "replacesPage": "p. 1" }""", "commentaryOnly adds only a comment")]
    [InlineData("""{ "record": "@I1@", "fact": "BIRT", "date": "1 JUN 1800", "quay": 2, "withdraw": "Wrong.", "replacesPage": "p. 1" }""", "withdraw deletes the fact")]
    [InlineData("""{ "record": "@I1@", "fact": "BIRT", "date": "1 JUN 1800", "quay": 2, "replacesPage": "p. 1" }""", "replacesPage corrects the page of a citation the fact already holds, so it needs citeOnly")]
    [InlineData("""{ "record": "@I1@", "fact": "BIRT", "date": "1 JUN 1800", "quay": 2, "citeOnly": true, "replacesPage": " " }""", "replacesPage must be a non-blank string")]
    public void TheReader_RefusesReplacesPageWhereItCannotApply(string fact, string expected)
    {
        var (errors, _) = Read(FindingJson(Locator, fact));

        Assert.Contains(errors, e => e.Contains("facts[0]") && e.Contains(expected));
    }

    [Theory]
    [InlineData("""{ "kind": "unlink-child", "child": "@I2@", "family": "@F1@", "replacesPage": "p. 1" }""", "replacesPage does not apply to a unlink-child relation")]
    [InlineData("""{ "kind": "spouse", "person": "@I1@", "spouse": "@I2@", "family": "@F1@", "commentary": "A comment.", "commentaryOnly": true, "replacesPage": "p. 1" }""", "commentaryOnly adds only a comment")]
    public void TheReader_RefusesReplacesPageOnARelationThatDoesNotCite(string relation, string expected)
    {
        var json = $$"""
            { "id": "F-1", "extract": "They were a couple.", "source": {{Locator}}, "target": { "xref": "@I1@" },
              "facts": [], "relations": [ {{relation}} ] }
            """;

        var (errors, _) = Read(json);

        Assert.Contains(errors, e => e.Contains("relations[0]") && e.Contains(expected));
    }
}
