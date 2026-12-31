using System.Security.Cryptography;
using System.Text.Json;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedCore.Tests;

public class DraftPackageToolTests : IDisposable
{
    readonly TempDocumentSessions _sessions = new();
    readonly string _dir;
    readonly string _out;
    readonly DraftChangesetTool _drafter;
    readonly DraftPackageTool _tool;

    public DraftPackageToolTests()
    {
        _dir = _sessions.NewFolder();
        _out = Path.Combine(_dir, "out");
        Directory.CreateDirectory(_out);
        var session = _sessions.Open(Ged, out string path);
        _drafter = new DraftChangesetTool(session, new ToolGate());
        _tool = new DraftPackageTool(path, new ToolGate());
    }

    public void Dispose()
    {
        _sessions.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    const string Ged = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME Gladys /Giedd/
        1 SEX F
        0 @I2@ INDI
        1 NAME Hiram /Giedd/
        1 SEX M
        0 @I3@ INDI
        1 NAME Gladys /Giedd/
        1 SEX F
        0 TRLR
        """;

    static string Finding(string id, string anchor, string fact, string date) => $$"""
        [ { "id": "{{id}}", "extract": "extract of {{id}}",
            "source": { "name": "Find a Grave", "locator": "Memorial #{{id}}", "class": "derivative", "information": "primary" },
            "target": { "xref": "{{anchor}}", "card": "enrich" },
            "facts": [ { "record": "{{anchor}}", "fact": "{{fact}}", "date": "{{date}}", "place": "Rugby", "quay": 2 } ] } ]
        """;

    static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);

    // A changeset written by draft_changeset, as a finished one would arrive.
    async Task<string> Drafted(string name, string findings)
    {
        string path = Path.Combine(_dir, name);
        var result = await _drafter.HandleAsync(
            JsonDocument.Parse(findings).RootElement.Clone(), Json(path), default, CancellationToken.None);
        Assert.True(Structured(result).GetProperty("success").GetBoolean(), Structured(result).GetRawText());
        return path;
    }

    string Write(string name, string content)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, content);
        return path;
    }

    Task<CallToolResult> Call(string[] changesets, bool overwrite = false, string proposal = "W67-test") =>
        _tool.HandleAsync(
            new DraftPackageArguments(Json(changesets), Json(_out), Json(proposal), overwrite ? Json(true) : default), CancellationToken.None);

    static JsonElement Structured(CallToolResult result) => result.StructuredContent!.Value;

    static string Text(CallToolResult result) => Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    Task<CallToolResult> CallAfter(string[] changesets, string[] after) =>
        _tool.HandleAsync(
            new DraftPackageArguments(Json(changesets), Json(_out), Json("W67-test"), default)
            {
                After = Json(after.Select(p => new { changesetPath = p, items = "all" })),
            }, CancellationToken.None);

    // An earlier, approved package: two births for Hiram, so a birth drafted against the tree as it is no longer selects one.
    const string TwoBirths = """
        { "items": [ { "item": 1, "ops": [
          { "op": "createOrUpdateVital", "record": "@I2@", "fact": "BIRT", "mode": "add", "date": "1899" },
          { "op": "createOrUpdateVital", "record": "@I2@", "fact": "BIRT", "mode": "add", "date": "1901" } ] } ] }
        """;

    [Fact]
    public async Task After_ChecksEachChangesetAgainstTheTreeTheEarlierChangesetsLeave_AndWritesNothingToIt()
    {
        string birth = await Drafted("b.changes.json", Finding("F-2", "@I2@", "BIRT", "1 Jan 1900"));
        string earlier = Write("earlier.changes.json", TwoBirths);

        var alone = Structured(await Call([birth]));
        File.Delete(alone.GetProperty("proposalPath").GetString()!);
        var after = Structured(await CallAfter([birth], [earlier]));

        Assert.True(alone.GetProperty("success").GetBoolean(), alone.GetRawText());
        Assert.False(after.GetProperty("success").GetBoolean());
        Assert.Contains(after.GetProperty("changesets")[0].GetProperty("errors").EnumerateArray(),
            e => e.GetString()!.StartsWith(birth) && e.GetString()!.Contains("ambiguous — 2 BIRT facts match"));
        Assert.Empty(Directory.GetFiles(_out));
    }

    [Fact]
    public async Task AnEarlierChangesetThatDoesNotApply_FailsEveryChangesetNamingIt()
    {
        string birth = await Drafted("b.changes.json", Finding("F-2", "@I2@", "BIRT", "1 Jan 1900"));
        string broken = Write("broken.changes.json", TwoBirths.Replace("@I2@", "@I9@"));

        var result = Structured(await CallAfter([birth], [broken]));

        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Contains(result.GetProperty("changesets")[0].GetProperty("errors").EnumerateArray(),
            e => e.GetString()!.StartsWith($"{birth}: after[0] {broken}: "));
    }

    [Fact]
    public async Task FinishedChangesets_AreWrittenAsOneNumberedProposalAndLeftUntouched()
    {
        string a = await Drafted("a.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"));
        string b = await Drafted("b.changes.json", Finding("F-2", "@I2@", "BIRT", "1 Jan 1900"));
        byte[] aBytes = File.ReadAllBytes(a);

        var structured = Structured(await Call([a, b]));

        Assert.True(structured.GetProperty("success").GetBoolean(), structured.GetRawText());
        string proposal = structured.GetProperty("proposalPath").GetString()!;
        Assert.Equal(Path.Combine(_out, "W67-test.md"), proposal);
        Assert.Equal(proposal, Assert.Single(Directory.GetFiles(_out)));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(proposal))), structured.GetProperty("proposalSha256").GetString());
        var changesets = structured.GetProperty("changesets").EnumerateArray().ToList();
        Assert.Equal([(1, a), (2, b)], changesets.Select(c => (c.GetProperty("number").GetInt32(), c.GetProperty("path").GetString()!)));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(aBytes)), changesets[0].GetProperty("sha256").GetString());
        Assert.Equal(aBytes, File.ReadAllBytes(a));

        string markdown = File.ReadAllText(proposal);
        Assert.Contains("## Changeset 1: a.changes.json", markdown);
        Assert.Contains("## Changeset 2: b.changes.json", markdown);
        Assert.Contains("> extract of F-1", markdown);
        Assert.Contains("> extract of F-2", markdown);
        Assert.Contains("derivative, primary", markdown);
        Assert.Contains("R1 (2)", markdown);
    }

    Task<CallToolResult> CallWithDeadEnds(string[] changesets, string[] deadEnds) =>
        _tool.HandleAsync(
            new DraftPackageArguments(Json(changesets), Json(_out), Json("W67-test"), default) { DeadEndPaths = Json(deadEnds) }, CancellationToken.None);

    [Fact]
    public async Task DeadEnds_AreListedAfterTheRecordsAndBeforeTheAdjudication_AndInNoChangeset()
    {
        string a = await Drafted("a.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"));
        string deadEnd = Write("F-dead.json", DeadEndFixture.File());

        var structured = Structured(await CallWithDeadEnds([a], [deadEnd]));

        Assert.True(structured.GetProperty("success").GetBoolean(), structured.GetRawText());
        string markdown = File.ReadAllText(structured.GetProperty("proposalPath").GetString()!);
        int records = markdown.IndexOf("\n## Records", StringComparison.Ordinal);
        int searches = markdown.IndexOf("\n## Searches that found nothing", StringComparison.Ordinal);
        int adjudication = markdown.IndexOf("\n## Adjudication", StringComparison.Ordinal);
        Assert.True(records < searches && searches < adjudication, markdown);
        string section = markdown[searches..adjudication];
        Assert.Contains("### F-dead", section);
        Assert.Contains("- Query: Ezra Quillfeather", section);
        Assert.Contains("- Filters: place:Larkspur, Fictional County; years:1840-1850", section);
        Assert.Contains("- Hits: 0", section);
        Assert.Contains("- Coverage: Larkspur, Fictional County, 1840–1850", section);
        Assert.Contains("- Spellings: Quillfeather, Quilfeather", section);
        Assert.Contains("- Accessed: 15 Dec 2026", section);
        Assert.Contains("> No results for Quillfeather, Larkspur, 1840-1850.", section);
        Assert.DoesNotContain("F-dead", markdown[..searches]);
    }

    [Fact]
    public async Task TheSearchThatFoundARecord_IsShownBesideItsSourceInTheRecords()
    {
        string a = await Drafted("a.changes.json", SearchFixture.On(Finding("F-1", "@I1@", "DEAT", "26 Mar 2013")));

        var structured = Structured(await Call([a]));

        Assert.True(structured.GetProperty("success").GetBoolean(), structured.GetRawText());
        string markdown = File.ReadAllText(structured.GetProperty("proposalPath").GetString()!);
        string record = markdown[markdown.IndexOf("### R1: F-1", StringComparison.Ordinal)..];
        Assert.Contains("""
            - Source: Find a Grave · Memorial #F-1 · derivative, primary
            - Query: Hannah Vale
            - Filters: birth:1785-1795; place:Massachusetts
            - Hits: 41
            - Coverage: Massachusetts, 1785–1795
            - Spellings: Vale, Vail
            """.ReplaceLineEndings(), record);
    }

    [Fact]
    public async Task WithoutDeadEnds_TheProposalHasNoSearchesSection()
    {
        string a = await Drafted("a.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"));

        var structured = Structured(await Call([a]));

        Assert.DoesNotContain("## Searches that found nothing", File.ReadAllText(structured.GetProperty("proposalPath").GetString()!));
    }

    [Fact]
    public async Task ADeadEndPathThatIsNotADeadEnd_IsRefused_AndNothingIsWritten()
    {
        string a = await Drafted("a.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"));
        string finding = Write("F-100.json", FindingFixtures.Read("F-100.json"));

        var result = await CallWithDeadEnds([a], [finding]);

        Assert.True(result.IsError);
        Assert.Contains("deadEndPaths[0]", Text(result));
        Assert.Empty(Directory.GetFiles(_out));
    }

    [Fact]
    public async Task TheArgumentACorrelatedFindingCarries_ReachesTheProposalFromTheChangesetAlone()
    {
        string findings = Finding("F-1", "@I1@", "DEAT", "26 Mar 2013").Replace(
            "\"id\": \"F-1\",",
            "\"id\": \"F-1\", \"argument\": { \"anchors\": [\"Wife of Hiram.\", { \"class\": \"A1\", \"text\": \"The record names Hiram as spouse.\" }], \"identity\": \"Two Gladys in the tree.\", \"exclusions\": [ { \"name\": \"Gladys Giedd\", \"xref\": \"@I3@\", \"fact\": \"a death in 1801\", \"finding\": \"F-7\" }, { \"xref\": \"@I3@\", \"contradiction\": { \"field\": \"sex\", \"record\": \"M\", \"tree\": \"F\" } } ], \"cautions\": \"Spelling varies.\", \"difficulty\": \"high\" },");
        string changeset = await Drafted("a.changes.json", findings);

        string proposal = Structured(await Call([changeset])).GetProperty("proposalPath").GetString()!;

        string markdown = File.ReadAllText(proposal).ReplaceLineEndings("\n");
        Assert.Contains("#### Why him\n\n- Wife of Hiram. [R1]\n- A1 The record names Hiram as spouse. [R1]\n", markdown);
        Assert.Contains("- Gladys Giedd (@I3@) is excluded by a death in 1801. [finding F-7]", markdown);
        Assert.Contains("- @I3@ is excluded by sex: record M, tree F. [R1]", markdown);
        Assert.Contains("#### Conflicts and cautions\n\n- Spelling varies. [R1]\n", markdown);
        Assert.Contains("#### Difficulty\n\nhigh\n", markdown);
    }

    [Fact]
    public async Task APackageOfTwoChangesets_HoldsTheFiveSectionsForEach_AndListsARecordBothCiteOnce()
    {
        string a = await Drafted("a.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"));
        string citedOnly = Finding("F-1", "@I1@", "DEAT", "26 Mar 2013").Trim().TrimStart('[').TrimEnd(']')
            .Replace("[ { \"record\": \"@I1@\", \"fact\": \"DEAT\", \"date\": \"26 Mar 2013\", \"place\": \"Rugby\", \"quay\": 2 } ]", "[]");
        string citing = Finding("F-2", "@I2@", "RESI", "1900").Replace("\"quay\": 2 }", "\"quay\": 2, \"cites\": [ { \"finding\": \"F-1\", \"quay\": 2 } ] }");
        string b = await Drafted("b.changes.json", citing.TrimEnd().TrimEnd(']') + ", " + citedOnly + " ]");

        var structured = Structured(await Call([a, b]));

        Assert.True(structured.GetProperty("success").GetBoolean(), structured.GetRawText());
        string markdown = File.ReadAllText(structured.GetProperty("proposalPath").GetString()!).ReplaceLineEndings("\n");
        foreach (string section in new[] { "### Entry\n", "### As the family page prints it\n", "### Claims\n", "### Identity\n", "### Records\n" })
            Assert.Equal(2, markdown.Split(section).Length - 1);
        Assert.Single(markdown.Split("> extract of F-1\n").Skip(1));
        Assert.Contains("**GLADYS GIEDD** (@I1@), **d. in Rugby, 26 March 2013** [R1].", markdown);
        Assert.Contains("**HIRAM GIEDD** (@I2@), **res. in Rugby, 1900** [R2, R1].", markdown);
    }

    [Fact]
    public async Task TheProposal_ShowsEachNewFactAsTheFamilyPagePrintsIt()
    {
        var session = _sessions.Open(Ged.ReplaceLineEndings("\n").Replace("0 TRLR", "0 @F1@ FAM\n1 HUSB @I2@\n1 CHIL @I3@\n0 TRLR"), out string path);
        string probate = Path.Combine(_dir, "p.changes.json");
        await new DraftChangesetTool(session, new ToolGate()).HandleAsync(
            JsonDocument.Parse(Finding("F-9", "@I2@", "PROB", "2 Jan 1900")).RootElement.Clone(), Json(probate), default, CancellationToken.None);
        File.Copy(path, Path.Combine(_dir, "before.ged"));

        var result = Structured(await new DraftPackageTool(path, new ToolGate()).HandleAsync(
            new DraftPackageArguments(Json(new[] { probate }), Json(_out), Json("W68"), default), CancellationToken.None));

        Assert.True(result.GetProperty("success").GetBoolean(), result.GetRawText());
        string markdown = File.ReadAllText(result.GetProperty("proposalPath").GetString()!).ReplaceLineEndings("\n");
        Assert.Contains("Cards, Hiram Giedd (@F1@):\n", markdown);
        Assert.Contains("Probate: 2 January 1900 at Rugby", markdown);
        Assert.DoesNotContain("Register sketch", markdown);
        Assert.Equal(File.ReadAllBytes(Path.Combine(_dir, "before.ged")), File.ReadAllBytes(path));
    }

    [Fact]
    public async Task WithReplaces_AChangesetWhoseOneFactChanged_ShowsOnlyThatClaimInFull()
    {
        string twoFacts = Finding("F-1", "@I1@", "DEAT", "26 Mar 2013").Replace("\"quay\": 2 } ]", "\"quay\": 2 }, { \"record\": \"@I1@\", \"fact\": \"RESI\", \"date\": \"1990\", \"place\": \"Rugby\", \"quay\": 2 } ]");
        string denied = await Drafted("denied.changes.json", twoFacts);
        string deniedProposal = Write("W66.md", "# Proposal: W66\n\n## Adjudication\n\n- **deny 1** the death is the burial's date\n");
        string fix = await Drafted("fix.changes.json", twoFacts.Replace("26 Mar 2013", "24 Mar 2013"));

        var structured = Structured(await _tool.HandleAsync(
            new DraftPackageArguments(Json(new[] { fix }), Json(_out), Json("W67-fix"), default)
            {
                Replaces = Json(new { proposalPath = deniedProposal, changesetPaths = new[] { denied } }),
            }, CancellationToken.None));

        Assert.True(structured.GetProperty("success").GetBoolean(), structured.GetRawText());
        string markdown = File.ReadAllText(structured.GetProperty("proposalPath").GetString()!).ReplaceLineEndings("\n");
        Assert.Contains("Replaces changeset 1 of W66.md, denied: deny 1 the death is the burial's date", markdown);
        Assert.Contains("- **Changed C1**: Set DEAT on @I1@: 24 MAR 2013 at Rugby: date \"26 MAR 2013\" → \"24 MAR 2013\"", markdown);
        Assert.Contains("- Unchanged since that review, accepted there: C2. They need no re-review.", markdown);
        Assert.Contains("| C1 | Set DEAT on @I1@: 24 MAR 2013 at Rugby | R1 (2) |", markdown);
        Assert.Contains("| C2 | unchanged since the denied review | |", markdown);
        Assert.DoesNotContain("RESI", markdown[..markdown.IndexOf("\n## Records", StringComparison.Ordinal)]);
    }

    [Fact]
    public async Task AReplacesThatCannotBeRead_IsRefusedNamingIt()
    {
        string a = await Drafted("a.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"));

        var result = await _tool.HandleAsync(
            new DraftPackageArguments(Json(new[] { a }), Json(_out), Json("p"), default)
            {
                Replaces = Json(new { proposalPath = Path.Combine(_dir, "missing.md"), changesetPaths = new[] { a } }),
            }, CancellationToken.None);

        Assert.True(result.IsError);
        Assert.StartsWith("replaces could not be read", Text(result));
    }

    [Fact]
    public async Task AChangesetThatCarriesArguments_StillValidatesAgainstTheDocument()
    {
        string findings = Finding("F-1", "@I1@", "DEAT", "26 Mar 2013").Replace(
            "\"id\": \"F-1\",", "\"id\": \"F-1\", \"argument\": { \"anchors\": [\"Wife of Hiram.\"], \"identity\": \"One Gladys in the tree.\" },");
        string changeset = await Drafted("a.changes.json", findings);

        var result = Structured(await Call([changeset]));

        Assert.True(result.GetProperty("success").GetBoolean(), result.GetRawText());
    }

    [Fact]
    public async Task AChangesetTheDocumentRejects_FailsTheCallNamingItAndWritesNothing()
    {
        string good = await Drafted("good.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"));
        string missingPerson = Write("bad.changes.json", """
            { "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateVital", "record": "@I99@", "fact": "DEAT", "date": "1900", "findings": ["F-9"] } ] } ],
              "findings": [ { "id": "F-9", "item": 1, "extract": "x", "source": { "name": "S", "locator": "p", "class": "derivative", "information": "primary" }, "claims": [] } ] }
            """);

        var structured = Structured(await Call([good, missingPerson]));

        Assert.False(structured.GetProperty("success").GetBoolean());
        Assert.Equal(JsonValueKind.Null, structured.GetProperty("proposalPath").ValueKind);
        var changesets = structured.GetProperty("changesets").EnumerateArray().ToList();
        Assert.Equal([true, false], changesets.Select(c => c.GetProperty("success").GetBoolean()));
        Assert.All(changesets[1].GetProperty("errors").EnumerateArray(), e => Assert.StartsWith(missingPerson, e.GetString()));
        Assert.NotEmpty(changesets[1].GetProperty("errors").EnumerateArray());
        Assert.Empty(Directory.GetFiles(_out));
    }

    [Fact]
    public async Task AHandWrittenChangeset_IsPresentedWithoutFindings()
    {
        string bare = Write("bare.changes.json", """
            { "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateVital", "record": "@I1@", "fact": "DEAT", "date": "1900" } ] } ] }
            """);

        var structured = Structured(await Call([bare]));

        Assert.True(structured.GetProperty("success").GetBoolean());
        Assert.Contains("Findings: none.", File.ReadAllText(structured.GetProperty("proposalPath").GetString()!));
    }

    [Fact]
    public async Task ARemoval_ShowsWhatTheTreeHoldsAndSaysWhenNoFindingBacksIt()
    {
        string removal = Write("removal.changes.json",
            """{ "items": [ { "item": 1, "ops": [ { "op": "deletePerson", "person": "@I3@" } ] } ] }""");

        var structured = Structured(await Call([removal]));

        string proposal = File.ReadAllText(structured.GetProperty("proposalPath").GetString()!).ReplaceLineEndings("\n");
        Assert.Contains("### Removed or changed", proposal);
        Assert.Contains("- **Gladys Giedd (@I3@)**, NAME (C1)\n  - Now: NAME Gladys /Giedd/\n  - After: removed\n  - Rests on no finding.", proposal);
    }

    [Fact]
    public async Task ADraftedCorrection_ShowsBothValuesTheRecordAndTheReason()
    {
        var session = _sessions.Open(Ged.Replace("1 NAME Hiram /Giedd/", "1 NAME Hiram /Giedd/\n1 BIRT\n2 DATE 1890"), out string path);
        string changeset = Path.Combine(_dir, "fix.changes.json");
        string finding = Finding("F-3", "@I2@", "BIRT", "1 JAN 1900")
            .Replace("\"quay\": 2", "\"quay\": 2, \"replaceHeld\": \"the register gives the later year\"");
        var drafted = await new DraftChangesetTool(session, new ToolGate()).HandleAsync(
            JsonDocument.Parse(finding).RootElement.Clone(), Json(changeset), default, CancellationToken.None);
        Assert.True(Structured(drafted).GetProperty("success").GetBoolean(), Structured(drafted).GetRawText());

        var structured = Structured(await new DraftPackageTool(path, new ToolGate()).HandleAsync(
            new DraftPackageArguments(Json(new[] { changeset }), Json(_out), Json("W67-test"), default), CancellationToken.None));

        string proposal = File.ReadAllText(structured.GetProperty("proposalPath").GetString()!);
        Assert.Contains("Now: BIRT (DATE 1890)", proposal);
        Assert.Contains("Rests on: R1. Reason: BIRT of @I2@ replaced: the register gives the later year", proposal);
    }

    [Fact]
    public async Task AChangesetThatOnlyAdds_HasNoRemovedOrChangedSection()
    {
        string birth = await Drafted("b.changes.json", Finding("F-2", "@I2@", "BIRT", "1 Jan 1900"));

        var structured = Structured(await Call([birth]));

        Assert.DoesNotContain("### Removed or changed", File.ReadAllText(structured.GetProperty("proposalPath").GetString()!));
    }

    [Fact]
    public async Task AChangesetThatIsNotJson_FailsNamingTheFile()
    {
        string broken = Write("broken.changes.json", "{ nope");

        var changeset = Structured(await Call([broken])).GetProperty("changesets")[0];

        Assert.False(changeset.GetProperty("success").GetBoolean());
        Assert.Contains("broken.changes.json is not a readable changeset", changeset.GetProperty("errors")[0].GetString());
    }

    [Fact]
    public async Task AMissingChangesetFile_FailsNamingItWithNoHash()
    {
        string missing = Path.Combine(_dir, "missing.changes.json");

        var changeset = Structured(await Call([missing])).GetProperty("changesets")[0];

        Assert.False(changeset.GetProperty("success").GetBoolean());
        Assert.Equal(JsonValueKind.Null, changeset.GetProperty("sha256").ValueKind);
        Assert.Contains("could not be read", changeset.GetProperty("errors")[0].GetString());
    }

    [Fact]
    public async Task AnExistingProposal_IsKeptUnlessOverwriteIsTrue()
    {
        string a = await Drafted("a.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"));
        string target = Path.Combine(_out, "W67-test.md");
        File.WriteAllText(target, "keep me");

        var refused = Structured(await Call([a]));
        Assert.False(refused.GetProperty("success").GetBoolean());
        Assert.Contains("already exists", Assert.Single(refused.GetProperty("errors").EnumerateArray()).GetString());
        Assert.Equal("keep me", File.ReadAllText(target));

        var replaced = Structured(await Call([a], overwrite: true));
        Assert.True(replaced.GetProperty("success").GetBoolean());
        Assert.Contains("# Proposal: W67-test", File.ReadAllText(target));
    }

    [Fact]
    public async Task TheSameChangesetsTwice_GiveTheSameProposalHash()
    {
        string a = await Drafted("a.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"));

        string first = Structured(await Call([a])).GetProperty("proposalSha256").GetString()!;
        string second = Structured(await Call([a], overwrite: true)).GetProperty("proposalSha256").GetString()!;

        Assert.Equal(first, second);
    }

    [Fact]
    public async Task AProposalThatWouldBeTheGedcom_IsRefusedAndTheGedcomIsUntouched()
    {
        string ged = Write(Path.Combine("out", "tree.md"), Ged);
        byte[] before = File.ReadAllBytes(ged);
        var tool = new DraftPackageTool(ged, new ToolGate());

        var result = await tool.HandleAsync(
            new DraftPackageArguments(Json(new[] { Path.Combine(_out, "a.changes.json") }), Json(_out), Json("tree"), Json(true)),
            CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Contains("is the GEDCOM file itself", Text(result));
        Assert.Equal(before, File.ReadAllBytes(ged));
    }

    [Fact]
    public async Task ABadRequest_IsRefusedNamingTheField()
    {
        string a = await Drafted("a.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"));

        var noFolder = await _tool.HandleAsync(new DraftPackageArguments(Json(new[] { a }), default, Json("p"), default), CancellationToken.None);
        var missingFolder = await _tool.HandleAsync(new DraftPackageArguments(Json(new[] { a }), Json(Path.Combine(_dir, "nope")), Json("p"), default), CancellationToken.None);
        var badName = await Call([a], proposal: "a/b");
        var noPaths = await _tool.HandleAsync(new DraftPackageArguments(default, Json(_out), Json("p"), default), CancellationToken.None);
        var emptyPaths = await Call([]);
        var twice = await Call([a, a]);

        Assert.All(new[] { noFolder, missingFolder, badName, noPaths, emptyPaths, twice }, r => Assert.True(r.IsError));
        Assert.Contains("folder is required", Text(noFolder));
        Assert.Contains("does not exist", Text(missingFolder));
        Assert.Contains("proposal", Text(badName));
        Assert.Contains("changesetPaths is required", Text(noPaths));
        Assert.Contains("at least one changeset", Text(emptyPaths));
        Assert.Contains("more than once", Text(twice));
        Assert.Empty(Directory.GetFiles(_out));
    }

    [Fact]
    public void TheInputSchema_TakesChangesetsNotFindings_ExceptDeadEndsToShow()
    {
        using var schema = JsonDocument.Parse(DraftPackageTool.InputSchemaJson);

        string[] properties = [.. schema.RootElement.GetProperty("properties").EnumerateObject().Select(p => p.Name)];
        Assert.Equal(["changesetPaths", "folder", "proposal", "overwrite", "sameNamePeople", "replaces", "deadEndPaths", "after"], properties);
    }

    [Fact]
    public async Task ChangesetsThatGradeOneExtractDifferently_FailTheCallNamingBothAndWriteNothing()
    {
        string a = await Drafted("a.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"));
        string b = await Drafted("b.changes.json", Finding("F-1", "@I2@", "BIRT", "1 Jan 1900").Replace("\"quay\": 2", "\"quay\": 1"));

        var structured = Structured(await Call([a, b]));

        Assert.False(structured.GetProperty("success").GetBoolean());
        Assert.True(structured.GetProperty("changesets").EnumerateArray().All(c => c.GetProperty("success").GetBoolean()));
        Assert.StartsWith("changeset 2 item 1 and changeset 1 item 1 cite Find a Grave, page \"Memorial #F-1\", with the same extract at QUAY 1 and QUAY 2",
            Assert.Single(structured.GetProperty("errors").EnumerateArray()).GetString());
        Assert.Empty(Directory.GetFiles(_out));
    }

    [Fact]
    public async Task AFactCitedFromItsOwnExcerptAtAnotherGrade_Passes()
    {
        string a = await Drafted("a.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013")
            .Replace("\"quay\": 2", "\"quay\": 1, \"excerpt\": \"of F-1\""));
        string b = await Drafted("b.changes.json", Finding("F-1", "@I2@", "BIRT", "1 Jan 1900"));

        var structured = Structured(await Call([a, b]));

        Assert.True(structured.GetProperty("success").GetBoolean(), structured.GetRawText());
    }

    [Fact]
    public async Task SameNamePeople_IsReadAndChecked()
    {
        string a = await Drafted("a.changes.json", Finding("F-1", "@I1@", "DEAT", "26 Mar 2013"));
        Task<CallToolResult> CallWith(object pairs) => _tool.HandleAsync(
            new DraftPackageArguments(Json(new[] { a }), Json(_out), Json("p"), default) { SameNamePeople = Json(pairs) }, CancellationToken.None);

        var unknown = Structured(await CallWith(new[] { new[] { "@NewI_a@", "@NewI_b@" } }));
        var malformed = await CallWith(new[] { new[] { "@NewI_a@" } });

        Assert.Contains("sameNamePeople names @NewI_a@, which no changeset in the package creates",
            unknown.GetProperty("errors").EnumerateArray().Select(e => e.GetString()));
        Assert.True(malformed.IsError);
        Assert.Contains("sameNamePeople[0] is not a pair of xrefs", Text(malformed));
    }

    [Fact]
    public void TheOutputSchema_NamesTheFieldsTheResultCarries()
    {
        using var schema = JsonDocument.Parse(DraftPackageTool.OutputSchemaJson);

        string[] required = [.. schema.RootElement.GetProperty("required").EnumerateArray().Select(r => r.GetString()!)];
        Assert.Equal(["success", "proposalPath", "proposalSha256", "changesets", "errors", "warnings"], required);
        var changeset = schema.RootElement.GetProperty("properties").GetProperty("changesets").GetProperty("items");
        Assert.Contains("sha256", changeset.GetProperty("required").EnumerateArray().Select(r => r.GetString()));
    }
}
