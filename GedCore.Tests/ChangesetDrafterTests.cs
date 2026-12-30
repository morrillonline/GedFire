using System.Text;
using System.Text.Json;
using GedCore.Drafting;
using GedCore.Policy;
using static GedCore.Tests.DraftTestSupport;
using static GedCore.Tests.HeldCitationFixtures;
using static GedCore.Tests.RelationDraftFixtures;

namespace GedCore.Tests;

/// <summary>
/// ChangesetDrafter itself: source planning, the findings table, the policy and validation that refuse a draft, the new
/// people a draft names, and end-to-end packaging. The ops each kind of claim compiles to are tested with the class that drafts them.
/// </summary>
public class ChangesetDrafterTests
{
    static JsonElement Json(DraftResult result) => ChangesetOf(result);

    static DraftSource Source(string name, string locator, string cls = "original", string info = "primary") =>
        new(name, null, null, locator, null, cls, info);

    // ---- sources ----

    [Fact]
    public void ACollectionNotInTheDocument_IsMintedOnceForEveryFinding()
    {
        var findings = new[]
        {
            Finding("F-1", Memorial("Memorial #1"), "extract one", [Fact("DEAT", "1 JAN 1900", "Salem", 2)], xref: "@I1@"),
            Finding("F-2", Memorial("Memorial #2"), "extract two", [Fact("BURI", null, "Salem Cemetery", 2, "@I2@")], xref: "@I2@"),
        };

        var result = new ChangesetDrafter(new FakeLookup()).Draft(findings);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var groups = Json(result).GetProperty("newSources");
        Assert.Equal(1, groups.GetArrayLength());
        Assert.Equal("@NewSource1@", groups[0].GetProperty("xref").GetString());
        Assert.All(Ops(result).Where(o => o.GetProperty("op").GetString() == "createOrUpdateVital"),
            o => Assert.Equal("@NewSource1@", o.GetProperty("citations")[0].GetProperty("source").GetString()));
        Assert.Single(result.Decisions, d => d.Kind == "minted-source");
    }

    [Fact]
    public void AnExistingSource_IsCitedAndNothingIsMinted()
    {
        var lookup = new FakeLookup(sources: new() { ["Find a Grave"] = "@S00007@" });

        var result = new ChangesetDrafter(lookup).Draft(
            [Finding("F-1", Memorial(), "x", [Fact("DEAT", "1 JAN 1900", "Salem", 2)])]);

        Assert.False(Json(result).TryGetProperty("newSources", out _));
        Assert.Equal("@S00007@", Ops(result)[0].GetProperty("citations")[0].GetProperty("source").GetString());
        Assert.Single(result.Decisions, d => d.Kind == "reused-source" && d.Detail.Contains("@S00007@"));
    }

    static DraftSource Collection(string name, string locator = "Memorial #1") =>
        new(name, null, null, locator, null, "derivative", "primary");

    [Fact]
    public void ATitleWithAPersonNameSuffix_CitesTheExistingCollection()
    {
        var lookup = new FakeLookup(sources: new() { ["Find a Grave"] = "@S00007@" });

        var result = new ChangesetDrafter(lookup).Draft(
            [Finding("F-1", Collection("Find a Grave - Harry Morrill"), "x", [Fact("DEAT", "1 JAN 1900", "Salem", 2)])]);

        Assert.False(Json(result).TryGetProperty("newSources", out _));
        Assert.Equal("@S00007@", Ops(result)[0].GetProperty("citations")[0].GetProperty("source").GetString());
        Assert.Equal("title \"Find a Grave - Harry Morrill\" → reusing @S00007@", Assert.Single(result.Decisions, d => d.Kind == "reused-source").Detail);
    }

    [Fact]
    public void AnExactTitle_IsPreferredToTheBareCollectionItReducesTo()
    {
        var lookup = new FakeLookup(sources: new() { ["Ancestry - Family Trees"] = "@S1@", ["Ancestry"] = "@S2@" });

        var result = new ChangesetDrafter(lookup).Draft(
            [Finding("F-1", Collection("Ancestry - Family Trees"), "x", [Fact("DEAT", "1 JAN 1900", "Salem", 2)])]);

        Assert.Equal("@S1@", Ops(result)[0].GetProperty("citations")[0].GetProperty("source").GetString());
    }

    [Fact]
    public void FindingsDifferingOnlyInTheNameSuffix_MintOneSourceWithTheBareTitle()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Collection("Find a Grave Index - Harry Morrill"), "x", [Fact("DEAT", "1900", null, 2)]),
            Finding("F-2", Collection("Find a Grave Index - Ann Blake", "Memorial #2"), "y", [Fact("BURI", null, "Salem", 2, "@I2@")], xref: "@I2@")]);

        var groups = Json(result).GetProperty("newSources");
        Assert.Equal(1, groups.GetArrayLength());
        Assert.Equal("Find a Grave Index", groups[0].GetProperty("ops")[0].GetProperty("title").GetString());
        Assert.All(Ops(result), o => Assert.Equal("@NewSource1@", o.GetProperty("citations")[0].GetProperty("source").GetString()));
        Assert.Equal(2, result.Decisions.Count(d => d.Kind == "minted-source" && d.Detail.Contains("→ minting new source @NewSource1@")));
    }

    [Fact]
    public void DistinctCollections_StillMintSeparately()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Collection("U.S., Social Security Death Index, 1935-2014 - Harry Morrill"), "x", [Fact("DEAT", "1900", null, 2)]),
            Finding("F-2", Collection("U.S., Social Security Death Index, 1935-2013 - Ann Blake"), "y", [Fact("BURI", null, "Salem", 2, "@I2@")], xref: "@I2@"),
            Finding("F-3", Collection("1950 United States Federal Census"), "z", [Fact("RESI", null, "Salem", 2, "@I3@")], xref: "@I3@")]);

        Assert.Equal(3, Json(result).GetProperty("newSources").GetArrayLength());
    }

    [Fact]
    public void TheSourceUrl_IsWrittenOnlyWhenEveryFindingAgrees()
    {
        var agreeing = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial(url: "https://example.org/fg"), "x", [Fact("DEAT", "1900", null, 2)]),
            Finding("F-2", Memorial(url: "https://example.org/fg"), "y", [Fact("BURI", null, "Salem", 2, "@I2@")], xref: "@I2@")]);
        var differing = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial(url: "https://example.org/1"), "x", [Fact("DEAT", "1900", null, 2)]),
            Finding("F-2", Memorial(url: "https://example.org/2"), "y", [Fact("BURI", null, "Salem", 2, "@I2@")], xref: "@I2@")]);

        string Source(DraftResult r) => Json(r).GetProperty("newSources")[0].GetProperty("ops")[0].GetRawText();
        Assert.Contains("https://example.org/fg", Source(agreeing));
        Assert.DoesNotContain("https://example.org", Source(differing));
        Assert.Contains(differing.Decisions, d => d.Kind == "open" && d.Detail.Contains("url"));
    }

    // ---- evidence carried by the changeset ----

    [Fact]
    public void TheChangeset_CarriesATableOfItsFindingsWithTheirEvidence()
    {
        var finding = Finding("F-1", Memorial("Memorial #1", url: "https://example.org/fg"), "Died 1 Jan 1900.", [Fact("DEAT", "1 JAN 1900", "Salem", 2)]);

        var result = new ChangesetDrafter(new FakeLookup()).Draft([finding]);

        var entry = Assert.Single(Json(result).GetProperty("findings").EnumerateArray());
        Assert.Equal("F-1", entry.GetProperty("id").GetString());
        Assert.Equal(1, entry.GetProperty("item").GetInt32());
        Assert.Equal("Died 1 Jan 1900.", entry.GetProperty("extract").GetString());
        var source = entry.GetProperty("source");
        Assert.Equal("@NewSource1@", source.GetProperty("ref").GetString());
        Assert.Equal(new[] { "Find a Grave", "Memorial #1", "https://example.org/fg", "derivative", "primary" },
            new[] { "name", "locator", "url", "class", "information" }.Select(p => source.GetProperty(p).GetString()));
        var claim = Assert.Single(entry.GetProperty("claims").EnumerateArray());
        Assert.Equal(("@I1@", "DEAT", "1 JAN 1900", "Salem", 2),
            (claim.GetProperty("record").GetString(), claim.GetProperty("fact").GetString(), claim.GetProperty("date").GetString(),
             claim.GetProperty("place").GetString(), claim.GetProperty("quay").GetInt32()));
    }

    [Fact]
    public void TheFindingsTable_GradesEachTextItCitesAndNamesAClaimsExcerpt()
    {
        var finding = Finding("F-1", Memorial(), "Died 1 Jan 1900, buried 3 Jan 1900.",
            [Fact("DEAT", "1 JAN 1900", null, 1, excerpt: "Died 1 Jan 1900"), Fact("BURI", "3 JAN 1900", null, 2)]);
        var marriage = Finding("F-2", Memorial("Memorial #2"), "Hiram Test, aged 42, married Ada Vale.",
            [Fact("MARR", "1842", null) with { Record = "@F1@" }], xref: "@I2@");
        var note = new DraftNote("@I1@", "N.") { Cites = [new DraftCite("F-2", 1, "aged 42")] };

        var result = new ChangesetDrafter(new FakeLookup()).Draft([finding], cited: [marriage], notes: [note]);

        var table = Json(result).GetProperty("findings").EnumerateArray().ToDictionary(f => f.GetProperty("id").GetString()!);
        static string Grades(JsonElement entry) => string.Join("; ", entry.GetProperty("grades").EnumerateArray()
            .Select(g => $"{g.GetProperty("quay").GetInt32()} {(g.TryGetProperty("excerpt", out var e) ? e.GetString() : "whole")}"));
        Assert.Equal("1 Died 1 Jan 1900; 2 whole", Grades(table["F-1"]));
        Assert.Equal("1 aged 42", Grades(table["F-2"]));
        var claims = table["F-1"].GetProperty("claims").EnumerateArray().ToList();
        Assert.Equal("Died 1 Jan 1900", claims[0].GetProperty("excerpt").GetString());
        Assert.False(claims[1].TryGetProperty("excerpt", out _));
    }

    [Fact]
    public void FindingsOfDifferentTargets_AreTabledUnderTheirOwnItems()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial("Memorial #1"), "x", [Fact("DEAT", "1900", null, 2)]),
            Finding("F-2", Memorial("Memorial #2"), "y", [Fact("BURI", null, "Salem", 2, "@I2@")], xref: "@I2@")]);

        Assert.Equal([("F-1", 1), ("F-2", 2)],
            Json(result).GetProperty("findings").EnumerateArray().Select(f => (f.GetProperty("id").GetString()!, f.GetProperty("item").GetInt32())));
    }

    [Fact]
    public void AnArgument_IsCarriedIntoTheFindingsTableAndTheOpsAreUntouched()
    {
        var plain = Finding("F-1", Memorial(), "x", [Fact("DEAT", "1 JAN 1900", "Salem", 2)]);
        var argument = System.Text.Json.Nodes.JsonNode.Parse("""{ "anchors": ["Born in Salem."], "identity": "Surveyed elsewhere.", "difficulty": "high" }""")!.AsObject();

        var without = new ChangesetDrafter(new FakeLookup()).Draft([plain]);
        var with = new ChangesetDrafter(new FakeLookup()).Draft([plain with { Argument = argument }]);

        Assert.Equal(without.Changeset!["items"]!.ToJsonString(), with.Changeset!["items"]!.ToJsonString());
        Assert.Equal(without.Changeset["newSources"]!.ToJsonString(), with.Changeset["newSources"]!.ToJsonString());
        Assert.Equal(without.Decisions.Select(d => (d.Kind, d.Detail)), with.Decisions.Select(d => (d.Kind, d.Detail)));
        Assert.Equal(argument.ToJsonString(), Json(with).GetProperty("findings")[0].GetProperty("argument").GetRawText());
        Assert.False(Json(without).GetProperty("findings")[0].TryGetProperty("argument", out _));
    }

    // ---- verification notes ----

    [Fact]
    public void AHighGradedFact_GetsNoNote()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", Memorial(), "x", [Fact("DEAT", "1900", null, 2)])]);

        Assert.DoesNotContain(Ops(result), o => o.GetProperty("op").GetString() == "createOrUpdateNote");
    }

    [Fact]
    public void AnAuthorsOwnVerificationNote_IsNotDuplicated()
    {
        DraftNote[] notes = [new("@I1@", "Needs independent verification: the birth is from one index.") { Cites = [new DraftCite("F-1", 1, null)] }];

        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", Memorial(info: "secondary"), "x", [Fact("BIRT", "1924", null, 1)])], notes: notes);

        Assert.Single(Ops(result), o => o.GetProperty("op").GetString() == "createOrUpdateNote");
    }

    [Fact]
    public void ANewSource_TakesTheFindingsPublication()
    {
        var source = Source("History", "p. 2") with { Publication = "Boston: Ames, 1890" };

        var result = new ChangesetDrafter(new FakeLookup()).Draft([Finding("F-1", source, "x", [Fact("BIRT", "1800", null)])]);

        var op = ChangesetOf(result).GetProperty("newSources")[0].GetProperty("ops")[0];
        Assert.Equal("Boston: Ames, 1890", op.GetProperty("publ").GetString());
        Assert.Equal("Boston: Ames, 1890",
            ChangesetOf(result).GetProperty("findings")[0].GetProperty("source").GetProperty("publication").GetString());
    }

    // ---- refusals ----

    [Fact]
    public void AnExcerptThatIsNotPartOfTheExtract_IsRefused()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", Memorial(), "DEATH 1 Jan 1900", [Fact("DEAT", "1 JAN 1900", null, 2, excerpt: "DEATH 2 Jan 1900")])]);

        Assert.Equal(
            ["findings[0].facts[0].excerpt is not part of the finding's extract; an excerpt quotes the extract word for word."],
            result.Errors);
    }

    [Fact]
    public void TwoClaimsQuotingTheWholeExtractAtDifferentGrades_AreRefused()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", Memorial(), "x", [Fact("DEAT", "1 JAN 1900", null, 1), Fact("BURI", "3 JAN 1900", null, 2)])]);

        Assert.Equal(
            ["findings[0].facts[1].quay is 2, but findings[0].facts[0] cites the same text of finding \"F-1\" at 1; one quoted text carries one grade, so give the differently graded claim its own excerpt."],
            result.Errors);
    }

    [Fact]
    public void ANewSpouseWithoutSex_IsRefused()
    {
        var finding = Finding("F-1", Memorial(), "x", [], card: "new-spouse") with
        {
            People = [new DraftPerson("@NewI1@", "Hester /Ambrose/", null)],
            Relations = [new DraftRelation(DraftRelation.Spouse, "@I1@", "@NewI1@", "@NewF1@", null, null, null, 2)],
        };

        var result = new ChangesetDrafter(new FakeLookup()).Draft([finding]);

        Assert.Equal(["findings[0].relations[0] places @NewI1@ as spouse, so its people entry needs sex (M or F) to type the role."], result.Errors);
    }

    [Fact]
    public void WithoutADocument_TheRulesTheFindingsDecideAreWordedAsTheDraftWordsThem()
    {
        var findings = new[]
        {
            Finding("F-1", Memorial(info: "secondary"), "x y", [Fact("BIRT", "1924", null, 2), Fact("DEAT", "1990", null, 1, "@NewI_x@", excerpt: "y")]),
        };

        var withoutDocument = ChangesetDrafter.CheckWithoutDocument(findings);
        var drafted = new ChangesetDrafter(new KnownRecordsLookup("@I1@")).Draft(findings).Errors;

        Assert.Equal(2, withoutDocument.Count);
        Assert.All(withoutDocument, error => Assert.Contains(error, drafted));
    }

    sealed class KnownRecordsLookup(params string[] records) : IDraftLookup
    {
        public IReadOnlyList<ExistingFact> FactsOn(string record, string tag) => [];
        public IReadOnlyList<string> NotesOn(string record) => [];
        public string? FindSource(string title, string? author) => null;
        public string? PersonName(string xref) => records.Contains(xref) ? "Ezra /Quillfeather/" : null;
        public bool? HasRecord(string xref) => records.Contains(xref);
        public bool? HoldsPeople => records.Any(r => r.StartsWith("@I", StringComparison.Ordinal));
    }

    // ---- the first person of an empty tree ----

    static DraftFinding OwnerStatement() =>
        Finding("F-1", new DraftSource("Statement of the tree's owner", null, null, "interview, 17 Dec 2026", null, "original", "secondary"),
            "Sarah Jane Ashby was born in 1802.", [Fact("BIRT", "1802", null, 2, "@NewI1@")], xref: "@NewI1@", card: null) with
        {
            People = [new DraftPerson("@NewI1@", "Sarah Jane /Ashby/", "F")],
        };

    [Fact]
    public void OnAnEmptyTree_ADeclaredPersonNoRelationLinks_IsAddedAsTheFirstPerson()
    {
        var result = new ChangesetDrafter(new KnownRecordsLookup()).Draft([OwnerStatement()]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var item = ChangesetOf(result).GetProperty("items")[0];
        Assert.Equal("@NewI1@", item.GetProperty("people")[0].GetProperty("xref").GetString());
        var ops = item.GetProperty("ops");
        Assert.Equal("createOrUpdatePerson", Verb(ops[0]));
        Assert.Equal("@NewI1@", ops[0].GetProperty("person").GetString());

        byte[] emptyTree = Encoding.UTF8.GetBytes("0 HEAD\r\n1 GEDC\r\n2 VERS 7.0\r\n0 TRLR\r\n");
        var applied = GedCore.Apply.ChangesetApplier.Run(emptyTree, GedCore.Apply.Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
    }

    [Fact]
    public void OnATreeThatHoldsPeople_ADeclaredPersonNoRelationLinks_IsRefused()
    {
        var result = new ChangesetDrafter(new KnownRecordsLookup("@I1@")).Draft([OwnerStatement()]);

        Assert.Equal(["@NewI1@ is declared in people but no relation links it to the tree."], result.Errors);
    }

    [Fact]
    public void ARecordTheDocumentLacks_IsRefusedAtEachPlaceItIsNamed()
    {
        var finding = Finding("F-1", Memorial(), "x", [Fact("DEAT", "1 JAN 1900", null, 2, "@I9@")], xref: "@I8@");

        var result = new ChangesetDrafter(new KnownRecordsLookup("@I1@")).Draft([finding]);

        Assert.Equal(
            ["findings[0].target.xref @I8@ is not a record in the document.", "findings[0].facts[0].record @I9@ is not a record in the document."],
            result.Errors);
    }

    [Fact]
    public void ExistingPeopleAndVoid_AreNotReportedAsMissingRecords()
    {
        var finding = Finding("F-1", Memorial(), "x", [Fact("DEAT", "1 JAN 1900", null, 2)]) with
        {
            ExistingPeople = ["@I7@"],
            Relations = [new DraftRelation(DraftRelation.Child, "", "@I1@", "@F1@", null, "@VOID@", null, 2)],
        };

        var result = new ChangesetDrafter(new KnownRecordsLookup("@I1@", "@F1@")).Draft([finding]);

        Assert.Equal(["findings[0].existingPeople[0] @I7@ is not an existing person in the document."], result.Errors);
    }
    [Fact]
    public void AQuayAboveWhatTheEvidenceSupports_IsRefusedNamingTheField()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", Memorial(info: "undetermined"), "x", [Fact("BIRT", "1924", null, 3)])]);

        Assert.False(result.Success);
        Assert.Null(result.Changeset);
        Assert.Contains("findings[0].facts[0].quay is 3", Assert.Single(result.Errors));
    }

    [Theory]
    [InlineData("original", "primary", 3, true)]
    [InlineData("original", "secondary", 3, false)]
    [InlineData("image copy", "undetermined", 2, true)]
    [InlineData("derivative", "primary", 2, true)]
    [InlineData("derivative", "primary", 3, false)]
    [InlineData("derivative", "secondary", 2, false)]
    [InlineData("authored", "primary", 1, true)]
    [InlineData("authored", "primary", 2, false)]
    [InlineData("user-contributed", "primary", 0, true)]
    [InlineData("user-contributed", "primary", 1, false)]
    public void TheQuayCeiling_FollowsSourceAndInformationClass(string cls, string info, int quay, bool accepted)
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", Memorial(cls: cls, info: info), "x", [Fact("BIRT", "1924", null, quay)])]);

        Assert.Equal(accepted, result.Success);
    }

    [Fact]
    public void AFactLevelClassOverride_RaisesTheCeilingForThatFactOnly()
    {
        var overridden = Fact("DEAT", "1900", null, 2) with { Information = "primary" };

        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", Memorial(info: "secondary"), "x", [overridden, Fact("BIRT", "1850", null, 2)])]);

        Assert.Equal(["findings[0].facts[1].quay is 2, but a derivative source with secondary information supports at most 1."], result.Errors);
    }

    [Fact]
    public void ATargetNameThatDiffersFromTheRecordedName_IsRefused()
    {
        var lookup = new FakeLookup(names: new() { ["@I1@"] = "Albert Augustus Beattie" });

        var result = new ChangesetDrafter(lookup).Draft(
            [Finding("F-1", Memorial(), "x", [Fact("DEAT", "1900", null, 2)], name: "Albert Agustus Beattie")]);

        Assert.Contains("findings[0].target.name", Assert.Single(result.Errors));
    }

    [Fact]
    public void ATargetNameThatMatchesIgnoringSlashesAndCase_IsAccepted()
    {
        var lookup = new FakeLookup(names: new() { ["@I1@"] = "Albert Beattie" });

        var result = new ChangesetDrafter(lookup).Draft(
            [Finding("F-1", Memorial(), "x", [Fact("DEAT", "1900", null, 2)], name: "albert /Beattie/")]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
    }

    [Fact]
    public void AuthorProseTheServersPolicyBans_IsRefused()
    {
        var policy = ChangesetPolicy.Load(new MemoryStream(Encoding.UTF8.GetBytes("""{ "bannedPhrases": ["Both readings are kept"] }""")));
        DraftNote[] notes = [new("@I1@", "Both readings are kept in the record.") { Cites = [new DraftCite("F-1", 2, null)] }];

        var result = new ChangesetDrafter(new FakeLookup(), policy).Draft(
            [Finding("F-1", Memorial(), "x", [Fact("DEAT", "1900", null, 2)])], notes: notes);

        Assert.False(result.Success);
        Assert.NotNull(result.Changeset);
        Assert.Contains("Both readings are kept", Assert.Single(result.Errors));
    }

    // ---- what the document already holds ----

    [Fact]
    public void TheSamePageGradedDifferentlyInTwoItems_IsDraftedAtEachItemsGrade()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial("Memorial #1"), "same", [Fact("DEAT", "1900", null, 2)], xref: "@I1@"),
            Finding("F-2", Memorial("Memorial #1", info: "secondary"), "same", [Fact("BIRT", "1850", null, 1, "@I2@")], xref: "@I2@")]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Equal([2, 1], Ops(result).Select(o => o.GetProperty("citations")[0].GetProperty("quay").GetInt32()));
    }

    // ---- a name corrected with a marriage, end to end ----

    const string RenameDocument = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I10@ INDI
        1 NAME George /Wadleigh/
        1 SEX M
        1 FAMS @F1@
        0 @I20@ INDI
        1 NAME Betty /Morrill/
        1 SEX F
        1 FAMS @F1@
        0 @F1@ FAM
        1 HUSB @I10@
        1 WIFE @I20@
        1 MARR
        2 DATE 22 OCT 1779
        0 TRLR
        """;

    static DraftFinding MarriageFinding(string id) =>
        new(id, new DraftSource($"Fictional register {id}", null, null, "page 1", null, "original", "primary"),
            "Joseph Wadleigh married Betty Morrill on 27 October 1779.",
            new DraftTarget("@I20@", null, "Betty Morrill"),
            [Text("NAME", "Joseph /Wadleigh/", 3, "@I10@"), Fact("MARR", "27 OCT 1779", null, 3, "@F1@")])
        {
            Relations = [new DraftRelation(DraftRelation.Spouse, "@I20@", "@I10@", "@F1@", null, null, null, 3)],
        };

    static DraftResult DraftMarriage(string document = RenameDocument, params DraftFinding[] findings)
    {
        var parsed = GedCore.Ged70.Ged70Parser.Read(new MemoryStream(Encoding.UTF8.GetBytes(document)));
        var lookup = new GedFire.Mcp.ModelDraftLookup(GedFire.Gen.ModelBuilder.Build(parsed));
        return new ChangesetDrafter(lookup).Draft(findings.Length == 0 ? [MarriageFinding("A"), MarriageFinding("B")] : findings);
    }

    [Fact]
    public void ABoundHusbandsName_IsUpdatedWithTheMarriage_AndThePreviousNameLeavesNoNote()
    {
        var drafted = DraftMarriage();
        Assert.True(drafted.Success, string.Join("; ", drafted.Errors));
        var changeset = GedCore.Apply.Changeset.Parse(drafted.Changeset!.ToJsonString());
        var original = Encoding.UTF8.GetBytes(RenameDocument);
        var validated = GedCore.Apply.ChangesetApplier.Run(original, changeset, [1], dryRun: true);
        Assert.True(validated.Success, string.Join("; ", validated.Errors));
        Assert.Contains(validated.Log, l => l.Contains("'George /Wadleigh/' → 'Joseph /Wadleigh/'"));
        var applied = GedCore.Apply.ChangesetApplier.Run(original, changeset, [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        var document = GedCore.Ged70.Ged70Parser.Read(new MemoryStream(applied.OutputBytes!));
        var husband = document.ByXref["@I10@"];
        Assert.Equal("Joseph /Wadleigh/", husband.FirstChild("NAME")!.PayloadValue);
        Assert.Equal(2, husband.FirstChild("NAME")!.ChildrenByTag("SOUR").Count());
        Assert.Equal("27 OCT 1779", document.ByXref["@F1@"].FirstChild("MARR")!.FirstChild("DATE")!.Value);
        Assert.DoesNotContain(husband.ChildrenByTag("NOTE"), n => n.FullValue().Contains("George"));
        var repeated = GedCore.Apply.ChangesetApplier.Run(applied.OutputBytes!, changeset, [1], dryRun: false);
        Assert.True(repeated.Success, string.Join("; ", repeated.Errors));
        Assert.Null(repeated.OutputBytes);
    }

    [Fact]
    public void AnExplicitExistingPersonBinding_DoesNotRequireARelationshipOp()
    {
        var finding = MarriageFinding("A") with { Relations = [], ExistingPeople = ["@I10@"] };
        var drafted = DraftMarriage(RenameDocument, finding);
        Assert.True(drafted.Success, string.Join("; ", drafted.Errors));
        Assert.DoesNotContain(Ops(drafted), o => o.GetProperty("op").GetString() == "createOrUpdateSpouse");
        Assert.Contains(Ops(drafted), o => o.GetProperty("record").GetString() == "@I10@" && o.GetProperty("fact").GetString() == "NAME");
    }

    [Fact]
    public void ANameFactDoesNotBindItsOwnRecord()
    {
        var finding = MarriageFinding("A") with { Relations = [] };
        var drafted = DraftMarriage(RenameDocument, finding);
        Assert.False(drafted.Success);
        Assert.Null(drafted.Changeset);
        Assert.Contains(drafted.Errors, e => e.Contains("facts[0].record @I10@ is not referenced"));
    }

    [Fact]
    public void AnUnknownExistingPersonBinding_IsRefused()
    {
        var finding = MarriageFinding("A") with { Relations = [], ExistingPeople = ["@I99@"] };
        var drafted = DraftMarriage(RenameDocument, finding);
        Assert.Contains(drafted.Errors, e => e.Contains("existingPeople[0] @I99@ is not"));
    }

    [Fact]
    public void ANameCanBeAddedToABoundPersonWithoutAnExistingName()
    {
        string document = RenameDocument.Replace("1 NAME George /Wadleigh/", "");
        var finding = MarriageFinding("A") with { Relations = [], ExistingPeople = ["@I10@"] };
        var drafted = DraftMarriage(document, finding);
        Assert.True(drafted.Success, string.Join("; ", drafted.Errors));
    }

    [Fact]
    public void AnUnchangedName_DoesNotCreateAPreviousNameNote()
    {
        var finding = MarriageFinding("A") with { Facts = [Text("NAME", "George /Wadleigh/", 3, "@I10@")] };
        var drafted = DraftMarriage(RenameDocument, finding);
        var applied = GedCore.Apply.ChangesetApplier.Run(Encoding.UTF8.GetBytes(RenameDocument),
            GedCore.Apply.Changeset.Parse(drafted.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        var person = GedCore.Ged70.Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I10@"];
        Assert.Empty(person.ChildrenByTag("NOTE"));
    }

    [Fact]
    public void ATargetSurnameChange_AlsoRequiresExplicitPermission()
    {
        var finding = MarriageFinding("A") with { Facts = [Text("NAME", "Betty /Other/", 3, "@I20@")] };
        Assert.Contains(DraftMarriage(RenameDocument, finding).Errors, e => e.Contains("allowSurnameChange"));
    }

    [Theory]
    [InlineData("Joseph /Other/")]
    [InlineData("Joseph")]
    [InlineData("Joseph //")]
    public void AChangedOrRemovedSurname_RequiresExplicitPermission(string name)
    {
        var finding = MarriageFinding("A");
        var fact = finding.Facts[0] with { Value = name };
        var refused = DraftMarriage(RenameDocument, finding with { Facts = [fact] });
        Assert.False(refused.Success);
        Assert.Contains(refused.Errors, e => e.Contains("allowSurnameChange"));
        var allowed = DraftMarriage(RenameDocument, finding with { Facts = [fact with { AllowSurnameChange = true }] });
        Assert.True(allowed.Success, string.Join("; ", allowed.Errors));
        Assert.Equal(name, Ops(allowed).Single(o => o.GetProperty("op").GetString() == "createOrUpdateVital").GetProperty("value").GetString());
    }

    [Fact]
    public void ANameCorrection_CannotKeepItsPreviousCitationsOnTheNewName()
    {
        var finding = MarriageFinding("A");
        var drafted = DraftMarriage(RenameDocument, finding with { Facts = [finding.Facts[0] with { ReplacedCitations = "keep" }] });
        Assert.False(drafted.Success);
        Assert.Contains(drafted.Errors, e => e.Contains("would then attest the new name"));
    }

    [Fact]
    public void ATargetPersonNameCorrection_StillCompilesAndApplies()
    {
        var finding = MarriageFinding("A") with
        {
            Relations = [],
            Facts = [Text("NAME", "Elizabeth /Morrill/", 3, "@I20@")],
        };
        var drafted = DraftMarriage(RenameDocument, finding);
        Assert.True(drafted.Success, string.Join("; ", drafted.Errors));
        var applied = GedCore.Apply.ChangesetApplier.Run(Encoding.UTF8.GetBytes(RenameDocument),
            GedCore.Apply.Changeset.Parse(drafted.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        var person = GedCore.Ged70.Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I20@"];
        Assert.Equal("Elizabeth /Morrill/", person.FirstChild("NAME")!.PayloadValue);
        Assert.DoesNotContain(person.ChildrenByTag("NOTE"), n => n.FullValue().Contains("Betty"));
    }

    [Fact]
    public void APreviouslyCitedName_IsCorrectedWithoutLeavingItsCitationsOrANote()
    {
        string document = RenameDocument.Replace("1 NAME George /Wadleigh/", """
            1 NAME George /Wadleigh/
            2 SOUR @S1@
            3 PAGE old page
            3 QUAY 1
            """).Replace("0 TRLR", "0 @S1@ SOUR\n1 TITL Earlier fictional register\n0 TRLR");
        var drafted = DraftMarriage(document, MarriageFinding("A"));
        Assert.True(drafted.Success, string.Join("; ", drafted.Errors));
        var applied = GedCore.Apply.ChangesetApplier.Run(Encoding.UTF8.GetBytes(document),
            GedCore.Apply.Changeset.Parse(drafted.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        var person = GedCore.Ged70.Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I10@"];
        Assert.Equal("Joseph /Wadleigh/", person.FirstChild("NAME")!.PayloadValue);
        Assert.DoesNotContain(person.FirstChild("NAME")!.ChildrenByTag("SOUR"), c => c.Value == "@S1@");
        Assert.DoesNotContain(person.ChildrenByTag("NOTE"), n => n.FullValue().Contains("George") || n.ChildrenByTag("SOUR").Any());
        var repeated = GedCore.Apply.ChangesetApplier.Run(applied.OutputBytes!,
            GedCore.Apply.Changeset.Parse(drafted.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(repeated.Success, string.Join("; ", repeated.Errors));
        Assert.Null(repeated.OutputBytes);
    }

    [Fact]
    public void ARepeatableFactWhoseDateSeveralHeldInstancesHave_IsRefusedNamingThem()
    {
        var lookup = new FakeLookup(facts: new() { ["@I1@|CENS"] = [Held("1900", "Salem"), Held("1900", "Lynn")] });

        var result = new ChangesetDrafter(lookup).Draft([Finding("F-1", Memorial(), "x", [Fact("CENS", "1900", "Maine", 1)])]);

        Assert.False(result.Success);
        Assert.Contains("findings[0].facts[0] CENS on @I1@ dated 1900 matches 2 existing CENS facts (1900 at Salem; 1900 at Lynn)", Assert.Single(result.Errors));
    }

    [Fact]
    public void ARepeatableYearMatchingTwoHeldDatesInThatYear_IsRefused()
    {
        var lookup = new FakeLookup(facts: new() { ["@I1@|CENS"] = [Held("01 JUN 1900"), Held("1900")] });

        var result = new ChangesetDrafter(lookup).Draft([Finding("F-1", Memorial(), "x", [Fact("CENS", "1900", null, 1)])]);

        Assert.Contains(result.Errors, e => e.Contains("matches 2 existing CENS facts (01 JUN 1900; 1900)"));
    }

    [Fact]
    public void EveryDecisionKindTheDrafterEmits_IsListed()
    {
        var lookup = new FakeLookup(
            sources: new() { ["Find a Grave"] = "@S1@" },
            facts: new() { ["@I1@|DEAT"] = [new ExistingFact(null, null, [new ExistingCitation("@S1@", "Memorial #0", null, 2)])] });

        var result = new ChangesetDrafter(lookup).Draft(
            [Finding("F-1", Memorial("Memorial #1"), "x", [Fact("DEAT", "1900", null, 1)])]);

        Assert.All(result.Decisions, d => Assert.Contains(d.Kind, DraftDecisionKinds.All));
    }

    // ---- one page cited at several grades ----

    static DraftNote Note(string text, int quay, string excerpt) =>
        new("@I1@", text) { Cites = [new DraftCite("F-1", quay, excerpt)] };

    [Fact]
    public void TwoNotesCitingOnePageAtDifferentGrades_DraftAsTwoNotesThatValidationAccepts()
    {
        var finding = Finding("F-1", Memorial(), "Born in Salem. Died in Salem.", []);

        var drafted = new ChangesetDrafter(new FakeLookup()).Draft(
            [], cited: [finding], notes: [Note("He was born in Salem.", 2, "Born in Salem."), Note("He died in Salem.", 1, "Died in Salem.")]);

        Assert.True(drafted.Success, string.Join("; ", drafted.Errors));
        var notes = Ops(drafted).Where(o => o.GetProperty("op").GetString() == "createOrUpdateNote").ToList();
        Assert.Equal([2, 1], notes.Select(n => Assert.Single(n.GetProperty("citations").EnumerateArray()).GetProperty("quay").GetInt32()));
        var validated = DryRun(drafted);
        Assert.True(validated.Success, string.Join("; ", validated.Errors));
    }

    [Fact]
    public void ANoteCitingOnePageAtTwoGrades_CarriesOneCitationPerGrade()
    {
        var note = new DraftNote("@I1@", "He was born and died in Salem.")
        {
            Cites = [new DraftCite("F-1", 2, "Born in Salem."), new DraftCite("F-1", 1, "Died in Salem.")],
        };

        var drafted = new ChangesetDrafter(new FakeLookup()).Draft(
            [], cited: [Finding("F-1", Memorial(), "Born in Salem. Died in Salem.", [])], notes: [note]);

        Assert.True(drafted.Success, string.Join("; ", drafted.Errors));
        var citations = Assert.Single(Ops(drafted)).GetProperty("citations").EnumerateArray().ToList();
        Assert.Equal([("Memorial #1", 2), ("Memorial #1", 1)],
            citations.Select(c => (c.GetProperty("page").GetString(), c.GetProperty("quay").GetInt32())));
        var validated = DryRun(drafted);
        Assert.True(validated.Success, string.Join("; ", validated.Errors));
    }

    [Fact]
    public void OneFactFromTwoFindingsOfOnePageAtDifferentGrades_IsAppliedWithBothCitations()
    {
        var drafted = new ChangesetDrafter(new FakeLookup()).Draft([
            Finding("F-1", Memorial(), "Died 1 Jan 1900.", [Fact("DEAT", "1 JAN 1900", null, 2)]),
            Finding("F-2", Memorial(), "Death 1 Jan 1900 in Salem.", [Fact("DEAT", "1 JAN 1900", null, 1)])]);
        Assert.True(drafted.Success, string.Join("; ", drafted.Errors));
        var citations = Assert.Single(Ops(drafted)).GetProperty("citations").EnumerateArray().ToList();
        Assert.All(citations, c => Assert.False(c.TryGetProperty("dataText", out _)));
        var changeset = GedCore.Apply.Changeset.Parse(drafted.Changeset!.ToJsonString());

        var applied = GedCore.Apply.ChangesetApplier.Run(Encoding.UTF8.GetBytes(LonePerson), changeset, [1], dryRun: false);

        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        var death = GedCore.Ged70.Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)).ByXref["@I1@"].FirstChild("DEAT")!;
        Assert.Equal([("Memorial #1", "2"), ("Memorial #1", "1")],
            death.ChildrenByTag("SOUR").Select(s => (s.FirstChild("PAGE")!.Value, s.FirstChild("QUAY")!.Value)));
        var repeated = GedCore.Apply.ChangesetApplier.Run(applied.OutputBytes!, changeset, [1], dryRun: false);
        Assert.True(repeated.Success, string.Join("; ", repeated.Errors));
        Assert.Null(repeated.OutputBytes);
    }

    [Fact]
    public void ANeverMarriedFact_DraftsAsACitedNmrOfZeroThatValidationAccepts()
    {
        var drafted = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", Memorial(), "Marital status: single.", [Text("NMR", "0", 2)], card: "new-spouse")]);

        var op = Assert.Single(Ops(drafted));
        Assert.Equal(("createOrUpdateVital", "NMR", "0"),
            (op.GetProperty("op").GetString(), op.GetProperty("fact").GetString(), op.GetProperty("value").GetString()));
        Assert.Equal("Memorial #1", Assert.Single(op.GetProperty("citations").EnumerateArray()).GetProperty("page").GetString());
        var validated = DryRun(drafted);
        Assert.True(validated.Success, string.Join("; ", validated.Errors));
    }

    // ---- findings that cite other findings ----

    static DraftResult Draft(params DraftFinding[] findings) => new ChangesetDrafter(new FakeLookup()).Draft(findings);

    [Fact]
    public void ANoteCitingAnUnknownFinding_IsRefused()
    {
        DraftNote note = new("@I1@", "N.") { Cites = [new DraftCite("F-9", 1, null)] };

        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [Finding("F-1", Source("Register", "p. 2"), "x", [Fact("BIRT", "1800", null)])], notes: [note]);

        Assert.Equal("notes[0].cites[0].finding \"F-9\" is not a finding of this draft, nor a finding file in or beside its folder (F-9.json).", Assert.Single(result.Errors));
    }

    [Fact]
    public void AFactCiteOfItsOwnFindingOrOfNoFinding_IsRefused()
    {
        var own = Finding("F-1", Source("Register", "p. 2"), "x", [Fact("BIRT", "1800", null) with { Cites = [new DraftCite("F-1", 2, null)] }]);
        var missing = Finding("F-1", Source("Register", "p. 2"), "x", [Fact("BIRT", "1800", null) with { Cites = [new DraftCite("F-9", 2, null)] }]);

        Assert.StartsWith("findings[0].facts[0].cites[0].finding \"F-1\" is the fact's own finding", Assert.Single(Draft(own).Errors));
        Assert.Equal("findings[0].facts[0].cites[0].finding \"F-9\" is not a finding of this draft, nor a finding file in or beside its folder (F-9.json).",
            Assert.Single(Draft(missing).Errors));
    }

    [Fact]
    public void ACiteGradingACitedFindingsTextDifferentlyFromItsOwnClaim_IsRefusedUntilGivenAnExcerpt()
    {
        var marriage = Finding("F-2", Source("Marriage Returns", "Return 88"), "Hiram Test, aged 42, married Ada Vale.",
            [Fact("MARR", "1842", null) with { Record = "@F1@" }], xref: "@I2@");
        DraftNote Citing(string? excerpt) => new("@I1@", "N.") { Cites = [new DraftCite("F-2", 1, excerpt)] };
        var drafter = new ChangesetDrafter(new FakeLookup());

        Assert.Equal(
            "notes[0].cites[0].quay is 1, but finding \"F-2\".facts[0] cites the same text of finding \"F-2\" at 2; one quoted text carries one grade, so give the differently graded claim its own excerpt.",
            Assert.Single(drafter.Draft([], cited: [marriage], notes: [Citing(null)]).Errors));
        Assert.Empty(drafter.Draft([], cited: [marriage], notes: [Citing("aged 42")]).Errors);
    }

    [Fact]
    public void ACitedFindingNoNoteOrFactCites_IsLeftOut()
    {
        var unused = Finding("F-2", Source("Marriage Returns", "Return 88"), "y", [], xref: "@I2@");

        var result = new ChangesetDrafter(new FakeLookup()).Draft([Finding("F-1", Source("Register", "p. 2"), "x", [Fact("BIRT", "1800", null)])], cited: [unused]);

        var changeset = Json(result);
        Assert.DoesNotContain(changeset.GetProperty("findings").EnumerateArray(), f => f.GetProperty("id").GetString() == "F-2");
        Assert.Single(changeset.GetProperty("newSources").EnumerateArray());
    }

    [Fact]
    public void ANoteCitationAboveTheCitedSourcesCeiling_IsRefused()
    {
        var index = Finding("F-1", Source("Index", "p. 2", cls: "derivative", info: "secondary"), "x", []);
        DraftNote note = new("@I1@", "N.") { Cites = [new DraftCite("F-1", 2, null)] };

        Assert.Contains("notes[0].cites[0].quay is 2", Assert.Single(new ChangesetDrafter(new FakeLookup()).Draft([index], notes: [note]).Errors));
    }

    [Fact]
    public void AFindingWithNothingOfItsOwn_IsOnlyCitedWhenANoteCitesIt()
    {
        var supporting = Finding("F-1", Source("Obituaries", "Star obituary"), "Hiram died 1873.", []);
        var author = Finding("F-2", Source("Register", "Register p. 2"), "Hiram.", [Fact("BIRT", "1800", null)]);
        DraftNote note = new("@I1@", "Two sources.") { Cites = [new DraftCite("F-1", 2, null)] };

        var result = new ChangesetDrafter(new FakeLookup()).Draft([supporting, author], notes: [note]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var table = Json(result).GetProperty("findings").EnumerateArray().ToDictionary(f => f.GetProperty("id").GetString()!);
        Assert.False(table["F-1"].TryGetProperty("item", out _));
        Assert.Equal(1, table["F-2"].GetProperty("item").GetInt32());
    }

    [Fact]
    public void AFindingWithNothingAndNoCitingNote_IsRefused()
    {
        var result = Draft(Finding("F-1", Source("Obituaries", "Star obituary"), "Hiram died 1873.", []));

        Assert.Equal("findings[0] has no facts or relations, and no note or fact cites it.", Assert.Single(result.Errors));
    }

    static DraftFinding BiographyFinding(params DraftFact[] facts) =>
        Finding("F-1", Source("Town History", "p. 12"), "Hiram kept the mill.", facts) with { Purpose = DraftFinding.BiographyPurpose };

    [Fact]
    public void ABiographyFindingANoteCites_IsDraftedAsTheNotesCitation()
    {
        DraftNote note = new("@I1@", "Hiram kept the mill.") { Cites = [new DraftCite("F-1", 2, null)] };

        var result = new ChangesetDrafter(new FakeLookup()).Draft([BiographyFinding()], notes: [note]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var op = Json(result).GetProperty("items")[0].GetProperty("ops")[0];
        Assert.Equal("p. 12", Assert.Single(op.GetProperty("citations").EnumerateArray()).GetProperty("page").GetString());
    }

    [Fact]
    public void ABiographyFindingNoNoteCites_IsRefusedByName_EvenWithFactsOfItsOwn()
    {
        var drafter = new ChangesetDrafter(new FakeLookup());

        var bare = drafter.Draft([BiographyFinding()], notes: []);
        var withFact = drafter.Draft([BiographyFinding(Fact("BIRT", "1800", null))], notes: []);

        Assert.Equal("findings[0] has purpose \"biography\", but no note entry cites finding \"F-1\".", Assert.Single(bare.Errors));
        Assert.Equal(bare.Errors, withFact.Errors);
    }

    [Fact]
    public void ABiographyFindingCheckedWithoutItsNotes_IsNotRefused()
    {
        Assert.Empty(new ChangesetDrafter(new FakeLookup()).Check([BiographyFinding()]));
        Assert.Empty(ChangesetDrafter.CheckWithoutDocument([BiographyFinding()]));
    }

    [Fact]
    public void ReplaceHeldIsCarriedIntoTheFindingsTable()
    {
        var lookup = new FakeLookup(facts: new() { ["@I1@|DEAT"] = [new ExistingFact("17 OCT 1810", null, [new ExistingCitation("@S1@", "p. 0", null, 3)])] });
        var finding = Finding("F-1", Source("Probate Records", "Case F-1"), "extract F-1",
            [Fact("DEAT", "BEF 27 SEP 1796", null, 2) with { ReplaceHeld = "1810 is the son's death" }]);

        var result = new ChangesetDrafter(lookup).Draft([finding]);

        var claim = Json(result).GetProperty("findings").EnumerateArray().Single().GetProperty("claims").EnumerateArray().Single();
        Assert.Equal("1810 is the son's death", claim.GetProperty("replaceHeld").GetString());
    }

    // ---- a source the finding names by xref, or gives no page ----

    [Fact]
    public void ASourceRef_CitesTheNamedSource_NotTheSameTitledSourceTheTitleWouldFind()
    {
        var result = DraftAgainstHeldCitations(HeldCitationFinding("@S2@", "entry 12", CiteOnlyFact("DEAT", "1873")));

        Assert.Equal("@S2@", SingleOp(result).GetProperty("citations")[0].GetProperty("source").GetString());
        Assert.Contains(result.Decisions, d => d.Kind == DraftDecisionKinds.ReusedSource && d.Detail.Contains("citing @S2@, the source the finding names"));
        Assert.Equal(["@S1@", "@S2@"], AppliedFact(result, "DEAT").ChildrenByTag("SOUR").Select(s => s.Value));
    }

    [Fact]
    public void ASourceRefTheDocumentDoesNotHold_IsRefused() =>
        Assert.Equal("findings[0].source.ref @S9@ is not a source in the document.",
            Assert.Single(DraftAgainstHeldCitations(HeldCitationFinding("@S9@", "entry 12", CiteOnlyFact("BIRT", "1 JUN 1800"))).Errors));

    [Fact]
    public void ASourceRefTitledOtherwiseThanTheFinding_IsRefused()
    {
        var finding = HeldCitationFinding("@S2@", "entry 12", CiteOnlyFact("BIRT", "1 JUN 1800"));
        finding = finding with { Source = finding.Source with { Name = "County Deeds" } };

        Assert.Contains("findings[0].source.ref @S2@ is titled \"Town Vital Records\", not \"County Deeds\"",
            Assert.Single(DraftAgainstHeldCitations(finding).Errors));
    }

    [Fact]
    public void WithoutALocator_AFactThatIsNotCiteOnly_IsRefusedWithoutTheDocument()
    {
        var finding = HeldCitationFinding("@S2@", null, new DraftFact("@I1@", "BURI", "1873", null, 2, null, null, null));

        Assert.Equal(
            "findings[0].facts[0] cites its finding, which has no locator; a finding without source.locator can only add to a held citation that has no page, through a citeOnly fact.",
            Assert.Single(ChangesetDrafter.CheckWithoutDocument([finding])));
    }

    // ---- new people, families and relatives ----

    [Fact]
    public void ANewPersonIsReportedAsADecision() =>
        Assert.Single(
            new ChangesetDrafter(new FakeLookup()).Draft([PeopleFinding(
                [Person("@NewI1@", "Mary /Test/", "F")], [Spouse("@I1@", "@NewI1@", "@NewF1@")])]).Decisions,
            d => d.Kind == DraftDecisionKinds.MintedPerson && d.Detail.Contains("Mary /Test/"));

    [Fact]
    public void ARelationQuayAboveTheSourcesCeiling_IsRefused()
    {
        var derivative = PeopleFinding([Person("@NewI1@", "Mary /Test/", "F")], [Spouse("@I1@", "@NewI1@", "@NewF1@", quay: 3)]) with
        {
            Source = CensusSource with { Class = "derivative", Information = "secondary" },
        };

        var result = new ChangesetDrafter(new FakeLookup()).Draft([derivative]);

        Assert.Contains("findings[0].relations[0].quay is 3", Assert.Single(result.Errors));
    }

    [Fact]
    public void APlaceholderNobodyDeclared_IsRefused()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([PeopleFinding([], [Spouse("@I1@", "@NewI9@", "@NewF1@")])]);

        Assert.Contains("@NewI9@, which is not declared", Assert.Single(result.Errors));
    }

    [Fact]
    public void ADeclaredPersonNoRelationLinks_IsRefused()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [PeopleFinding([Person("@NewI1@", "Mary /Test/", "F")], [], [RecordFact("@I1@", "DEAT", "1900", null)])]);

        Assert.Contains("@NewI1@ is declared in people but no relation links it", Assert.Single(result.Errors));
    }

    [Fact]
    public void TwoDeclarationsOfOnePlaceholderThatDisagree_AreRefused()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft([
            PeopleFinding([Person("@NewI1@", "Mary /Test/", "F")], [Spouse("@I1@", "@NewI1@", "@NewF1@")]),
            PeopleFinding([Person("@NewI1@", "Marie /Test/", "F")], [Spouse("@I1@", "@NewI1@", "@NewF1@")], id: "F-2")]);

        Assert.Contains(result.Errors, e => e.Contains("declared with a different name or sex"));
    }

    [Fact]
    public void ARealXrefInPeople_IsRefused()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [PeopleFinding([Person("@I9@", "Mary /Test/", "F")], [Spouse("@I1@", "@I9@", "@NewF1@")])]);

        Assert.Contains(result.Errors, e => e.Contains("must be a new-record placeholder"));
    }

    [Fact]
    public void ANewPartnerWithoutAFamily_IsRefused()
    {
        var spouse = new DraftRelation(DraftRelation.Spouse, "@I1@", "@NewI1@", null, null, null, null, 2);

        var result = new ChangesetDrafter(new FakeLookup()).Draft([PeopleFinding([Person("@NewI1@", "Mary /Test/", "F")], [spouse])]);

        Assert.Contains("relations[0].family is required", Assert.Single(result.Errors));
    }

    [Fact]
    public void AFactOnAnUndeclaredPlaceholderRecord_IsRefused()
    {
        var result = new ChangesetDrafter(new FakeLookup()).Draft(
            [PeopleFinding([], [], [RecordFact("@NewF7@", "MARR", "1842", null)])]);

        Assert.Contains("facts[0].record @NewF7@", Assert.Single(result.Errors));
    }

    [Fact]
    public void ANewFatherForAPersonWhoHasOne_IsRefused()
    {
        var result = new ChangesetDrafter(new RelativeLookup()).Draft([NewFatherFinding("Seth /Morrill/")]);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("already has the father Nathaniel Morrill (@I2@)"));
    }

    [Theory]
    [InlineData(DraftRelation.Child, "the tree holds no link of @I4@ as a child of @F1@")]
    [InlineData(DraftRelation.Parent, "the tree holds no link of @I1@ as the father of @I4@")]
    [InlineData(DraftRelation.Spouse, "the tree holds no family of @I1@ and @I4@ as partners")]
    public void ACommentaryOnlyRelationOnALinkTheTreeDoesNotHold_IsRefused(string kind, string expected)
    {
        var relation = kind switch
        {
            DraftRelation.Child => PryceChild("@I4@", quay: 0),
            DraftRelation.Parent => new DraftRelation(DraftRelation.Parent, "@I4@", "@I1@", null, "father", null, null, 0),
            _ => new DraftRelation(DraftRelation.Spouse, "@I1@", "@I4@", null, null, null, null, 0),
        };

        var result = PryceDrafter().Draft([PryceFinding("F-1", relation with { CommentaryOnly = true, Commentary = "A comment." })]);

        Assert.Equal($"findings[0].relations[0].commentaryOnly: {expected}; a comment citing no source goes only on a link the tree holds.",
            Assert.Single(result.Errors));
    }

    const string MarriedDocument = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Hiram /Test/
        1 SEX M
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Mary /Test/
        1 SEX F
        1 FAMS @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        0 @F2@ FAM
        0 TRLR
        """;

    static ChangesetDrafter Married(params string[] families) => new(new FakeLookup(couples: new() { ["@I1@+@I2@"] = families }));

    [Fact]
    public void ASpouseRelationBetweenExistingPartners_CompilesOntoTheirFamily_AndCreatesNone()
    {
        var finding = PeopleFinding([], [Spouse("@I1@", "@I2@", "@NewF1@")], [RecordFact("@NewF1@", "MARR", "1842", null)]);

        var result = Married("@F1@").Draft([finding]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var ops = Ops(result);
        Assert.Equal("@F1@", ops.Single(o => Verb(o) == "createOrUpdateSpouse").GetProperty("family").GetString());
        Assert.Equal("@F1@", ops.Single(o => Verb(o) == "createOrUpdateVital").GetProperty("record").GetString());
        Assert.DoesNotContain("@NewF1@", result.Changeset!.ToJsonString());
        Assert.Contains(result.Decisions, d => d.Kind == "resolved" && d.Detail == "@I1@ and @I2@ are already partners in @F1@, so relations[0].family compiles onto it instead of creating @NewF1@");
        var applied = GedCore.Apply.ChangesetApplier.Run(Encoding.UTF8.GetBytes(MarriedDocument), GedCore.Apply.Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        Assert.Equal(2, GedReader.Read(applied.OutputBytes!).Records.Count(r => r.Tag == "FAM"));
    }

    [Fact]
    public void ASpouseRelationNamingAnotherExistingFamily_IsRefusedWithTheSharedOne()
    {
        var result = Married("@F1@").Draft([PeopleFinding([], [Spouse("@I1@", "@I2@", "@F2@")])]);

        Assert.Equal("findings[0].relations[0].family @F2@ is not the family of @I1@ and @I2@, who are already partners in @F1@; name that family or leave family out.",
            Assert.Single(result.Errors));
    }

    [Fact]
    public void ASpouseRelationForPartnersInSeveralFamilies_IsRefusedListingThem()
    {
        var result = Married("@F1@", "@F3@").Draft([PeopleFinding([], [Spouse("@I1@", "@I2@", "@NewF1@")])]);

        Assert.Equal("findings[0].relations[0]: @I1@ and @I2@ are already partners in 2 families (@F1@, @F3@); give the family this relation belongs to.",
            Assert.Single(result.Errors));
    }

    // ---- moving and unlinking a child ----

    [Fact]
    public void AMoveFromAFamilyThatDoesNotListTheChild_IsRefused()
    {
        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(Move("@NewF1@", "@F2@"))]);

        Assert.Contains("findings[0].relations[0].from: @I4@ is not a child of @F2@", Assert.Single(result.Errors));
    }

    [Fact]
    public void AMoveIntoTheSameFamily_IsRefused()
    {
        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(Move("@F1@", "@F1@", husb: null, wife: null))]);

        Assert.Contains("a move needs two different families", Assert.Single(result.Errors));
    }

    [Fact]
    public void AMoveFromAFamilyTheDraftCreates_IsRefused()
    {
        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(Move("@F2@", "@NewF9@", husb: null, wife: null))]);

        Assert.Contains("is a family this draft creates", Assert.Single(result.Errors));
    }

    [Fact]
    public void AMoveOfAChildTheLookupCannotJudge_IsNotRefused()
    {
        var unknown = new DraftRelation(DraftRelation.Child, "", "@I9@", "@NewF1@", null, null, null, 2) { From = "@F7@" };

        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(unknown)]);

        Assert.True(result.Success, string.Join("; ", result.Errors));
    }

    [Fact]
    public void UnlinkChildFromAFamilyThatDoesNotListTheChild_IsRefused()
    {
        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(UnlinkChild("@F2@"))]);

        Assert.Contains("findings[0].relations[0].family: @I4@ is not a child of @F2@", Assert.Single(result.Errors));
    }

    [Fact]
    public void ARemovalOnlyFinding_IsNotTakenForAnEmptyOne()
    {
        var result = new ChangesetDrafter(new FamilyLookup()).Draft([MoveFinding(UnlinkChild("@F1@"))]);

        Assert.DoesNotContain(result.Errors, e => e.Contains("has no facts or relations"));
    }
}
