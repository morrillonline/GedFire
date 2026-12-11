using System.Text;
using System.Text.Json;
using GedCore.Apply;
using GedCore.Drafting;
using GedCore.Ged70;
using static GedCore.Tests.DraftTestSupport;

namespace GedCore.Tests;

/// <summary>
/// NoteOpDrafter, driven through ChangesetDrafter: each note entry is one biography note with the author's text and only its
/// own cites; a held note is named by the start of its text; replace, after and withdraw draft the exact held text, and apply
/// leaves the person's notes in the order the entries describe.
/// </summary>
public class NoteOpDrafterTests
{
    const string Mill = "Nathaniel kept the grist mill on the Blackwater brook for nearly forty years.";
    const string Selectman = "He served two terms as a selectman.";

    const string Document = $"""
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Nathaniel /Ash/
        1 SEX M
        1 NOTE {Mill}
        2 SOUR @S1@
        3 PAGE p. 12
        1 NOTE {Selectman}
        2 SOUR @S2@
        3 PAGE 7:3
        0 @S1@ SOUR
        1 TITL Mills and Millers of the Blackwater Valley
        0 @S2@ SOUR
        1 TITL Town Register
        0 TRLR
        """;

    static FakeLookup Lookup(params string[] notes) => new(
        sources: new() { ["Town Register"] = "@S2@", ["Mills and Millers of the Blackwater Valley"] = "@S1@" },
        names: new() { ["@I1@"] = "Nathaniel /Ash/" },
        notes: new() { ["@I1@"] = notes.Length == 0 ? [Mill, Selectman] : notes });

    static DraftFinding Cited(string id, string name, string locator) =>
        Finding(id, new DraftSource(name, null, null, locator, null, "original", "primary"), $"extract {id}", []);

    static readonly DraftFinding[] Evidence =
    [
        Cited("F-1", "Town Register", "4:77"),
        Cited("F-2", "Ash Family Bible", "family record page"),
        Cited("F-3", "Town Register", "9:27"),
    ];

    static DraftNote Note(string text, params string[] findings) =>
        new("@I1@", text) { Cites = [.. findings.Select(f => new DraftCite(f, 2, null))] };

    static DraftResult Draft(params DraftNote[] notes) => Draft(Lookup(), notes);

    static DraftResult Draft(FakeLookup lookup, params DraftNote[] notes) => new ChangesetDrafter(lookup).Draft([], cited: Evidence, notes: notes);

    static GedDocument Applied(DraftResult draft)
    {
        Assert.True(draft.Success, string.Join("; ", draft.Errors));
        var changeset = Changeset.Parse(draft.Changeset!.ToJsonString());
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(Document), changeset, [.. changeset.Items.Select(i => i.Number)], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        return Ged70Parser.Read(new MemoryStream(applied.OutputBytes!));
    }

    static string[] Notes(GedDocument doc) => [.. doc.ByXref["@I1@"].ChildrenByTag("NOTE").Select(n => n.FullValue())];

    static string[] Pages(GedRecord note) => [.. note.ChildrenByTag("SOUR").Select(s => s.FirstChild("PAGE")!.Value)];

    static string? Str(JsonElement op, string name) => op.TryGetProperty(name, out var value) ? value.GetString() : null;

    // ---- one note per entry ----

    [Fact]
    public void EachEntry_IsItsOwnNote_WithOnlyItsOwnCitations_InTheOrderGiven()
    {
        var draft = Draft(Note("He married Mercy Whitfield.", "F-1"), Note("They had four children.", "F-2"));

        var notes = OpsOf(draft, "createOrUpdateNote");
        Assert.Equal(["He married Mercy Whitfield.", "They had four children."], notes.Select(n => Str(n, "text")));
        Assert.Equal(["4:77", "family record page"], notes.Select(n => Assert.Single(n.GetProperty("citations").EnumerateArray()).GetProperty("page").GetString()));
        Assert.All(notes, n => Assert.Equal("biography", Str(n, "purpose")));
        Assert.Equal([Mill, Selectman, "He married Mercy Whitfield.", "They had four children."], Notes(Applied(draft)));
    }

    [Fact]
    public void ANoteCitingThreeFindings_IsOneNoteWithThreeCitations()
    {
        var draft = Draft(Note("He married Mercy Whitfield in Andover.", "F-1", "F-2", "F-3"));

        var note = Assert.Single(OpsOf(draft, "createOrUpdateNote"));
        Assert.Equal(["4:77", "family record page", "9:27"], note.GetProperty("citations").EnumerateArray().Select(c => c.GetProperty("page").GetString()));
        Assert.Equal(["F-1", "F-2", "F-3"], note.GetProperty("findings").EnumerateArray().Select(f => f.GetString()));
    }

    [Fact]
    public void ANoteOfTwoParagraphs_KeepsItsBlankLineThroughDraftAndApply()
    {
        const string text = "He married Mercy Whitfield.\n\nThey settled in Salisbury.";

        var draft = Draft(Note(text, "F-1"));

        Assert.Equal(text, Str(Assert.Single(OpsOf(draft, "createOrUpdateNote")), "text"));
        Assert.Equal(text, Notes(Applied(draft))[^1]);
    }

    // ---- replace, after and withdraw ----

    [Fact]
    public void Replace_RewritesTheNamedNoteInPlace_WithOnlyItsNewCitations_AndDeletesASourceLeftUncited()
    {
        var draft = Draft(Note("Nathaniel kept the grist mill for forty years.", "F-1") with { Replace = "Nathaniel kept" });

        var op = Assert.Single(OpsOf(draft, "createOrUpdateNote"));
        Assert.Equal((Mill, "drop"), (Str(op, "note"), Str(op, "replacedCitations")));
        Assert.True(op.GetProperty("deleteUncitedSources").GetBoolean());
        Assert.Contains(draft.Decisions, d => d.Kind == "resolved" && d.Detail.StartsWith("replaced: the note \"Nathaniel kept the grist mill"));
        var doc = Applied(draft);
        Assert.Equal(["Nathaniel kept the grist mill for forty years.", Selectman], Notes(doc));
        Assert.Equal(["4:77"], Pages(doc.ByXref["@I1@"].ChildrenByTag("NOTE").First()));
        Assert.False(doc.ByXref.ContainsKey("@S1@"));
    }

    [Fact]
    public void After_PlacesTheNoteDirectlyAfterTheNamedNote_AndEntriesAfterOneNoteKeepTheirOrder()
    {
        var draft = Draft(Note("A.", "F-1") with { After = "Nathaniel kept" }, Note("B.", "F-2") with { After = "Nathaniel kept" });

        Assert.Equal([Mill, "A."], OpsOf(draft, "createOrUpdateNote").Select(n => Str(n, "after")));
        Assert.Equal([Mill, "A.", "B.", Selectman], Notes(Applied(draft)));
    }

    [Fact]
    public void AReplacementWithTheTextOfAnotherNote_IsRefused()
    {
        var draft = Draft(Note(Selectman, "F-1") with { Replace = "Nathaniel kept" });

        Assert.Equal("notes[0].text is the text of another note on @I1@, \"He served two terms as a selectman.\"; withdraw this one instead.",
            Assert.Single(draft.Errors));
    }

    [Fact]
    public void AReplacementWithAfter_MovesTheNote()
    {
        var draft = Draft(Note("He kept the mill.", "F-1") with { Replace = "Nathaniel kept", After = "He served" });

        Assert.Equal([Selectman, "He kept the mill."], Notes(Applied(draft)));
    }

    [Fact]
    public void Withdraw_ByAUniqueStart_DeletesTheNoteWithItsCitations_AndASourceLeftUncited()
    {
        var draft = Draft(DraftNote.Withdrawal("@I1@", "Nathaniel kept", "the mill was his father's"));

        var op = Assert.Single(OpsOf(draft, "deleteNote"));
        Assert.Equal(Mill, Str(op, "note"));
        Assert.True(op.GetProperty("deleteUncitedSources").GetBoolean());
        Assert.Contains(draft.Decisions, d => d.Kind == "resolved" && d.Detail.EndsWith("on @I1@, the mill was his father's"));
        var doc = Applied(draft);
        Assert.Equal([Selectman], Notes(doc));
        Assert.False(doc.ByXref.ContainsKey("@S1@"));
    }

    [Fact]
    public void AStartCopiedFromThePage_MatchesAcrossLineBreaksAndRunsOfSpaces()
    {
        var draft = Draft(Lookup("He served two terms\nas a  selectman."), DraftNote.Withdrawal("@I1@", "He served two terms as a selectman", "repeated"));

        Assert.Equal("He served two terms\nas a  selectman.", Str(Assert.Single(OpsOf(draft, "deleteNote")), "note"));
    }

    [Fact]
    public void AWholeTextThatStartsAnotherNote_NamesItsOwnNote()
    {
        var draft = Draft(Lookup("He kept the mill.", "He kept the mill. He sold it in 1850."), DraftNote.Withdrawal("@I1@", "He kept the mill.", "repeated"));

        Assert.Equal("He kept the mill.", Str(Assert.Single(OpsOf(draft, "deleteNote")), "note"));
    }

    [Theory]
    [InlineData("He kept", "notes[0].match: \"He kept\" starts 2 notes on @I1@: \"He kept the mill.\"; \"He kept the store.\"; quote more of the one you mean.")]
    [InlineData("He sold", "notes[0].match: @I1@ holds no note that starts \"He sold\".")]
    public void AStartNamingNoNoteOrSeveral_IsRefusedListingThem(string start, string error)
    {
        var draft = Draft(Lookup("He kept the mill.", "He kept the store."), DraftNote.Withdrawal("@I1@", start, "repeated"));

        Assert.Equal(error, Assert.Single(draft.Errors));
    }

    [Fact]
    public void AfterNamingANoteThisChangesetWithdraws_IsRefused()
    {
        var draft = Draft(DraftNote.Withdrawal("@I1@", "Nathaniel kept", "repeated"), Note("A.", "F-1") with { After = "Nathaniel kept" });

        Assert.Equal("notes[1].after: @I1@ holds no note that starts \"Nathaniel kept\".", Assert.Single(draft.Errors));
    }

    [Fact]
    public void ReplaceNamingANoteAnEarlierEntryRewrote_IsRefused()
    {
        var draft = Draft(Note("He kept the mill.", "F-1") with { Replace = "Nathaniel kept" }, Note("He ran it.", "F-1") with { Replace = "He kept" });

        Assert.Equal("notes[1].replace: @I1@ holds no note that starts \"He kept\".", Assert.Single(draft.Errors));
    }

    // ---- refusals before drafting ----

    // Knows which records the document holds, which the plain fake cannot say.
    sealed class RecordsLookup : IDraftLookup
    {
        public IReadOnlyList<ExistingFact> FactsOn(string record, string tag) => [];
        public IReadOnlyList<string> NotesOn(string record) => [];
        public string? FindSource(string title, string? author) => null;
        public string? PersonName(string xref) => xref == "@I1@" ? "Nathaniel /Ash/" : null;
        public bool? HasRecord(string xref) => xref is "@I1@" or "@F1@";
    }

    [Fact]
    public void ANoteWithNoCites_IsRefused() =>
        Assert.Equal("notes[0] has no cites; a biography note cites the findings that support it.", Assert.Single(Draft(Note("He kept the mill.")).Errors));

    [Theory]
    [InlineData("@F1@", "notes[0].record @F1@ is not a person; a biography note belongs on a person.")]
    [InlineData("@I9@", "notes[0].record @I9@ is not a record in the document.")]
    public void ANoteOnNoPerson_IsRefused(string record, string error)
    {
        var draft = new ChangesetDrafter(new RecordsLookup()).Draft([], cited: Evidence, notes: [Note("He kept the mill.", "F-1") with { Record = record }]);

        Assert.Equal(error, Assert.Single(draft.Errors));
    }

    // ---- which item a note joins ----

    [Fact]
    public void ANote_JoinsTheItemOfThePersonsBiographyCard_ElseAnItemOfItsOwn()
    {
        var death = Finding("F-4", Memorial(), "Died 1861.", [Fact("DEAT", "1861", null)], card: "enrich-death");
        var biography = Finding("F-5", Memorial("Memorial #2"), "Buried 1861.", [Fact("BURI", "1861", null)], card: "Biography");
        var note = Note("He kept the mill.", "F-1");

        var withCards = new ChangesetDrafter(Lookup()).Draft([death, biography], cited: Evidence, notes: [note]);
        var alone = Draft(note);

        var items = ChangesetOf(withCards).GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(items[1].GetProperty("ops").EnumerateArray(), o => Str(o, "op") == "createOrUpdateNote");
        Assert.DoesNotContain(items[0].GetProperty("ops").EnumerateArray(), o => Str(o, "op") == "createOrUpdateNote");
        Assert.Equal("@I1@ Nathaniel Ash Biography", Assert.Single(ChangesetOf(alone).GetProperty("items").EnumerateArray()).GetProperty("target").GetString());
    }

    // ---- citations ----

    [Fact]
    public void ABiographyNote_EarnsItsNewCitation_AndCarriesItsCommentaryInTheFootnote()
    {
        DraftNote note = new("@I1@", "He kept the mill.") { Cites = [new DraftCite("F-2", 2, null, "The family record gives his trade.")] };

        var draft = Draft(note);

        var changeset = Changeset.Parse(draft.Changeset!.ToJsonString());
        var dryRun = ChangesetApplier.Run(Encoding.UTF8.GetBytes(Document), changeset, [1], dryRun: true);
        Assert.Equal("family record page", Assert.Single(Assert.Single(dryRun.Changes.Biographies).NewCitations).Page);
        var written = Applied(draft).ByXref["@I1@"].ChildrenByTag("NOTE").Last();
        Assert.Equal("The family record gives his trade.", Assert.Single(written.ChildrenByTag("SOUR")).FirstChild("NOTE")!.FullValue());
    }

    [Fact]
    public void ANoteCitingAFindingAboutAnotherPerson_CitesItsRecordOnly_AndDraftsNothingFromIt()
    {
        var marriage = Finding("F-6", new DraftSource("Marriage Returns", null, null, "Return 88", null, "original", "primary"),
            "Nathaniel Ash married Mercy Whitfield.", [Fact("BIRT", "1794", null, record: "@I2@")], xref: "@I2@");

        var draft = new ChangesetDrafter(Lookup()).Draft([], cited: [marriage], notes: [Note("He married Mercy Whitfield.", "F-6")]);

        Assert.True(draft.Success, string.Join("; ", draft.Errors));
        var op = Assert.Single(Ops(draft));
        Assert.Equal("Return 88", Assert.Single(op.GetProperty("citations").EnumerateArray()).GetProperty("page").GetString());
        var cited = Assert.Single(ChangesetOf(draft).GetProperty("findings").EnumerateArray());
        Assert.False(cited.TryGetProperty("item", out _));
    }

    // ---- citation texts the page prints as biography ----

    const string Unsure = "We do not know for sure where Abel was born.";
    const string Freeman = "We find that by 1640 Abel became a freeman.";
    const string Roxbury = "Abel Thorne died in Roxbury.";

    const string PrintedTexts = $"""
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Abel /Thorne/
        2 SOUR @S1@
        3 PAGE p. 4
        2 SOUR @S2@
        3 DATA
        4 TEXT {Unsure}
        2 SOUR @S2@
        3 DATA
        4 TEXT {Freeman}
        2 SOUR @S3@
        3 PAGE p. 9
        3 DATA
        4 TEXT Inline: TRUE|{Roxbury}
        1 SEX M
        1 NOTE Abel kept the mill.
        2 SOUR @S1@
        3 PAGE p. 5
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Ruth /Thorne/
        1 FAMC @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 CHIL @I2@
        0 @S1@ SOUR
        1 TITL Town Book
        0 @S2@ SOUR
        1 TITL Personal note
        1 NOTE Personal note
        2 CONT NoCitation: TRUE|
        0 @S3@ SOUR
        1 TITL Roxbury Records
        0 TRLR
        """;

    static DraftResult DraftPrinted(params DraftNote[] notes) =>
        new ChangesetDrafter(new GedFire.Mcp.ModelDraftLookup(SiteTestSupport.Build70(PrintedTexts))).Draft([], notes: notes);

    static GedDocument AppliedPrinted(DraftResult draft)
    {
        Assert.True(draft.Success, string.Join("; ", draft.Errors));
        var changeset = Changeset.Parse(draft.Changeset!.ToJsonString());
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(PrintedTexts), changeset, [.. changeset.Items.Select(i => i.Number)], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        return Ged70Parser.Read(new MemoryStream(applied.OutputBytes!));
    }

    [Fact]
    public void Withdrawals_ReachTheCitationTextsThePagePrints_DeletingAPersonalNoteCitation_AndOnlyARealSourcesText()
    {
        var draft = DraftPrinted(
            DraftNote.Withdrawal("@I1@", "We do not know for sure", "rewritten"),
            DraftNote.Withdrawal("@I1@", "We find that by 1640", "rewritten"),
            DraftNote.Withdrawal("@I1@", "Abel Thorne died in Roxbury", "rewritten"));

        Assert.Equal(["deleteCitation", "deleteCitation", "deleteCitationText"], Ops(draft).Select(Verb));
        Assert.Equal([Unsure, Freeman, $"Inline: TRUE|{Roxbury}"], Ops(draft).Select(o => Str(o, "text")));
        Assert.Equal("p. 9", Str(OpsOf(draft, "deleteCitationText")[0], "page"));
        Assert.DoesNotContain(draft.Decisions, d => d.Kind == DraftDecisionKinds.AlsoPrints);
        Assert.Empty(GedCore.Contract.ChangesetContract.Check(ChangesetOf(draft)).Errors);

        var doc = AppliedPrinted(draft);
        var name = doc.ByXref["@I1@"].FirstChild("NAME")!;
        Assert.Equal(["@S1@", "@S3@"], name.ChildrenByTag("SOUR").Select(s => s.Value));
        Assert.Null(name.ChildrenByTag("SOUR").Last().FirstChild("DATA"));
        Assert.Equal("p. 9", name.ChildrenByTag("SOUR").Last().FirstChild("PAGE")!.Value);

        string html = SiteTestSupport.AllHtml(SiteTestSupport.Generate(GedFire.Gen.ModelBuilder.Build(doc)));
        Assert.DoesNotContain("We do not know", html);
        Assert.DoesNotContain("by 1640", html);
        Assert.DoesNotContain("died in Roxbury", html);
        Assert.Contains("Abel kept the mill.", html);
    }

    [Fact]
    public void TheDraft_ListsEveryCitationTextThePageStillPrints_ForAPersonItWritesNotesFor()
    {
        var draft = DraftPrinted(DraftNote.Withdrawal("@I1@", "We find", "rewritten"));

        Assert.Equal(
            [$"@I1@'s page also prints the citation text of @S2@ on the name: \"{Unsure}\"",
             $"@I1@'s page also prints the citation text of @S3@ on the name: \"{Roxbury}\""],
            draft.Decisions.Where(d => d.Kind == DraftDecisionKinds.AlsoPrints).Select(d => d.Detail));
    }

    [Fact]
    public void AStartNamingANoteAndACitationText_IsRefusedListingThem()
    {
        var draft = DraftPrinted(DraftNote.Withdrawal("@I1@", "Abel", "rewritten"));

        Assert.Equal("notes[0].match: \"Abel\" starts 2 paragraphs on @I1@: the note \"Abel kept the mill.\"; " +
                     "the citation text of @S3@ on the name \"Abel Thorne died in Roxbury.\"; quote more of the one you mean.", Assert.Single(draft.Errors));
    }

    [Fact]
    public void AStartNamingSeveralCitationTexts_IsRefusedListingThem()
    {
        var draft = DraftPrinted(DraftNote.Withdrawal("@I1@", "We", "rewritten"));

        Assert.Equal("notes[0].match: \"We\" starts 2 paragraphs on @I1@: the citation text of @S2@ on the name \"We do not know for sure where Abel was born.\"; " +
                     "the citation text of @S2@ on the name \"We find that by 1640 Abel became a freeman.\"; quote more of the one you mean.", Assert.Single(draft.Errors));
    }

    [Fact]
    public void ACitationTextAnEarlierEntryWithdrew_CannotBeWithdrawnAgain()
    {
        var draft = DraftPrinted(DraftNote.Withdrawal("@I1@", "We do not know", "x"), DraftNote.Withdrawal("@I1@", "We do not know", "x"));

        Assert.Equal("notes[1].match: @I1@ holds no note that starts \"We do not know\".", Assert.Single(draft.Errors));
    }

    // ---- notes under the name, and shared notes ----

    const string Freed = "By 1640, Abel became a freeman.";
    const string CalledAbe = "He was called Abe.";
    const string Ferry = "The Thornes kept the ferry.";

    const string NameAndSharedNotes = $"""
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Abel /Thorne/
        2 SOUR @S1@
        3 PAGE p. 4
        2 NOTE {Freed}
        3 SOUR @S3@
        4 PAGE p. 9
        2 NOTE {CalledAbe}
        1 SEX M
        1 SNOTE @N1@
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Ruth /Thorne/
        1 FAMC @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 CHIL @I2@
        0 @N1@ SNOTE {Ferry}
        0 @S1@ SOUR
        1 TITL Town Book
        0 @S3@ SOUR
        1 TITL Roxbury Records
        0 TRLR
        """;

    static DraftResult DraftOn(string document, params DraftNote[] notes) =>
        new ChangesetDrafter(new GedFire.Mcp.ModelDraftLookup(SiteTestSupport.Build70(document))).Draft([], notes: notes);

    static GedDocument AppliedTo(string document, DraftResult draft)
    {
        Assert.True(draft.Success, string.Join("; ", draft.Errors));
        Assert.Empty(GedCore.Contract.ChangesetContract.Check(ChangesetOf(draft)).Errors);
        var changeset = Changeset.Parse(draft.Changeset!.ToJsonString());
        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(document), changeset, [.. changeset.Items.Select(i => i.Number)], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        return Ged70Parser.Read(new MemoryStream(applied.OutputBytes!));
    }

    static string PageOf(GedDocument doc) => SiteTestSupport.FamilyPage(SiteTestSupport.Generate(GedFire.Gen.ModelBuilder.Build(doc)));

    [Fact]
    public void AWithdrawal_ReachesACitedNoteUnderTheName_DeletingItWithItsCitations_AndTheNamesOwnCitationStays()
    {
        Assert.Contains(Freed, PageOf(Ged70Parser.Parse(NameAndSharedNotes)));

        var draft = DraftOn(NameAndSharedNotes, DraftNote.Withdrawal("@I1@", "By 1640, Abel", "rewritten"));

        var op = Assert.Single(Ops(draft));
        Assert.Equal(("deleteNote", "NAME", Freed), (Verb(op), Str(op, "fact"), Str(op, "note")));
        Assert.True(op.GetProperty("deleteUncitedSources").GetBoolean());
        Assert.Contains(draft.Decisions, d => d.Kind == "resolved" && d.Detail == $"withdrawn: the note on the name \"{Freed}\" of @I1@, rewritten");
        Assert.Equal([$"@I1@'s page also prints the note on the name: \"{CalledAbe}\""],
            draft.Decisions.Where(d => d.Kind == DraftDecisionKinds.AlsoPrints).Select(d => d.Detail));

        var doc = AppliedTo(NameAndSharedNotes, draft);
        Assert.Equal(["SOUR", "NOTE"], doc.ByXref["@I1@"].FirstChild("NAME")!.Children.Select(c => c.Tag));
        Assert.False(doc.ByXref.ContainsKey("@S3@"));
        string page = PageOf(doc);
        Assert.DoesNotContain("By 1640", page);
        Assert.Contains(CalledAbe, page);
    }

    [Fact]
    public void AWithdrawal_ReachesAnUncitedNoteUnderTheName()
    {
        var draft = DraftOn(NameAndSharedNotes, DraftNote.Withdrawal("@I1@", "He was called", "rewritten"));

        Assert.Equal(("deleteNote", "NAME", CalledAbe), (Verb(Ops(draft)[0]), Str(Ops(draft)[0], "fact"), Str(Ops(draft)[0], "note")));
        string page = PageOf(AppliedTo(NameAndSharedNotes, draft));
        Assert.DoesNotContain(CalledAbe, page);
        Assert.Contains(Freed, page);
    }

    [Fact]
    public void AWithdrawal_ReachesASharedNote_RemovingThePointerAndTheNoteNothingElsePointsTo()
    {
        Assert.Contains(Ferry, PageOf(Ged70Parser.Parse(NameAndSharedNotes)));

        var draft = DraftOn(NameAndSharedNotes, DraftNote.Withdrawal("@I1@", "The Thornes kept", "rewritten"));

        var op = Assert.Single(Ops(draft));
        Assert.Equal(("deleteNote", null, Ferry), (Verb(op), Str(op, "fact"), Str(op, "note")));
        var doc = AppliedTo(NameAndSharedNotes, draft);
        Assert.Null(doc.ByXref["@I1@"].FirstChild("SNOTE"));
        Assert.False(doc.ByXref.ContainsKey("@N1@"));
        Assert.DoesNotContain(Ferry, PageOf(doc));
    }
}
