using GedCore.Drafting;
using GedCore.Proposals;

namespace GedCore.Tests;

public class ProposalWriterTests
{
    sealed class Tree : IProposalTree
    {
        public Dictionary<string, HeldPerson> People { get; } = [];
        public Dictionary<string, HeldFamily> Families { get; } = [];
        public HeldPerson? Person(string xref) => People.GetValueOrDefault(xref);
        public HeldFamily? Family(string xref) => Families.GetValueOrDefault(xref);
        public string? SourceTitle(string xref) => xref == "@S1@" ? "Find a Grave" : null;
    }

    static Tree Gladys() => new()
    {
        People =
        {
            ["@I1@"] = new HeldPerson("Gladys Giedd", [new HeldFact("BIRT", "1850", "Salem"), new HeldFact("RESI", "1880", "Rugby")],
                [new HeldMarriage("@F1@", "Hiram Giedd", new HeldFact("MARR", "1875", null))], ["She kept the mill."]),
            ["@I2@"] = new HeldPerson("Hiram Giedd", [], [], []),
        },
        Families = { ["@F1@"] = new HeldFamily("@I2@", "@I1@") },
    };

    const string Finding = """
        { "id": "F-1", "item": 1, "extract": "Died 1 Jan 1900.\nBuried at Salem.",
          "source": { "ref": "@S1@", "name": "Find a Grave", "author": "Volunteers", "url": "https://example.org/fg", "locator": "Memorial #1",
                      "accessed": "2 FEB 2026", "class": "derivative", "information": "primary" },
          "claims": [ { "record": "@I1@", "fact": "DEAT", "date": "1 JAN 1900", "place": "Salem", "quay": 2, "class": "original" },
                      { "relation": "child", "person": "@I1@", "other": "@I2@", "family": "@F1@", "quay": 1 } ],
          "grades": [ { "quay": 2 } ] }
        """;

    const string DeathOp = """
        { "op": "createOrUpdateVital", "record": "@I1@", "fact": "DEAT", "date": "1 JAN 1900", "place": "Salem",
          "citations": [{ "source": "@S1@", "page": "Memorial #1", "quay": 2, "findings": ["F-1"] }], "findings": ["F-1"] }
        """;

    static string Changeset(string ops = DeathOp, string findings = Finding, string people = "") => $$"""
        { "items": [ { "item": 1, "target": "@I1@ Gladys enrich-death", "people": [ {{people}} ], "ops": [ {{ops}} ] } ], "findings": [ {{findings}} ] }
        """;

    static ProposalChangeset Presented(string name = "a.changes.json", string? json = null, string sha = "abc123") =>
        new(name, sha, json ?? Changeset());

    static string Write(params ProposalChangeset[] changesets) => Write(null, null, changesets);

    static string Write(IProposalTree? tree, DeniedProposal? replaces, params ProposalChangeset[] changesets)
    {
        var document = ProposalWriter.Write("W67-test", changesets, tree, replaces);
        Assert.True(document.Success, string.Join("; ", document.Errors));
        return document.Markdown!.ReplaceLineEndings("\n");
    }

    static string Section(string markdown, string heading, int changeset = 1)
    {
        int start = markdown.IndexOf($"## Changeset {changeset}:", StringComparison.Ordinal);
        start = markdown.IndexOf($"### {heading}\n", start, StringComparison.Ordinal) + heading.Length + 5;
        int end = new[] { markdown.IndexOf("\n## ", start, StringComparison.Ordinal), markdown.IndexOf("\n### ", start, StringComparison.Ordinal) }
            .Where(i => i >= 0).Min();
        return markdown[start..end].Trim();
    }

    [Fact]
    public void EachChangeset_GetsANumberedSectionNamingItsFileAndHash_WithItsFiveSectionsInOrder()
    {
        string markdown = Write(Presented("one.changes.json", sha: "aaa"), Presented("two.changes.json", sha: "bbb"));

        Assert.Contains("# Proposal: W67-test", markdown);
        Assert.Contains("- File: `one.changes.json`", markdown);
        Assert.Contains("- SHA-256: `bbb`", markdown);
        foreach (int n in new[] { 1, 2 })
        {
            int at = markdown.IndexOf($"## Changeset {n}: {(n == 1 ? "one" : "two")}.changes.json", StringComparison.Ordinal);
            int[] sections = [.. new[] { "### Entry\n", "### As the family page prints it\n", "### Claims\n", "### Identity\n", "### Records\n" }
                .Select(h => markdown.IndexOf(h, at, StringComparison.Ordinal))];
            Assert.True(at >= 0 && sections[0] > at && sections.Zip(sections.Skip(1)).All(p => p.First < p.Second), markdown);
        }
        Assert.True(markdown.IndexOf("\n## Records\n", StringComparison.Ordinal) < markdown.IndexOf("\n## Adjudication\n", StringComparison.Ordinal));
    }

    [Fact]
    public void TheEntry_PrintsWhatTheTreeHoldsPlain_AndWhatTheChangesetWritesBold_MarkedWithItsRecords()
    {
        string markdown = Write(Gladys(), null, Presented());

        Assert.Equal(
            "**GLADYS GIEDD** (@I1@), b. in Salem, 1850; **d. in Salem, 1 Jan. 1900** [R1]; res. in Rugby, 1880; m. 1875, Hiram Giedd.",
            Section(markdown, "Entry"));
    }

    [Fact]
    public void WithoutATree_TheEntryShowsOnlyWhatTheChangesetWrites_AndNamesANewPersonFromItsDeclaration()
    {
        const string link = """
            { "op": "createOrUpdateSpouse", "person": "@I1@", "spouse": "@NewI1@", "family": "@NewF1@", "marriage": { "date": "1875" },
              "familyCitations": [{ "source": "@S1@", "page": "Memorial #1", "quay": 1, "findings": ["F-1"] }], "findings": ["F-1"] }
            """;

        string entry = Section(Write(Presented(json: Changeset($"{DeathOp}, {link}", people: """{ "xref": "@NewI1@", "name": "Hiram /Giedd/", "sex": "M" }"""))), "Entry");

        Assert.Contains("**@I1@** (@I1@), **d. in Salem, 1 Jan. 1900** [R1]; m. **1875**, **Hiram Giedd** [R1].", entry);
        Assert.Contains("**HIRAM GIEDD** (@NewI1@) — new to the tree, m. **1875**, **@I1@** [R1].", entry);
    }

    [Fact]
    public void EachCommentary_IsLetteredOnceInTheEntry_AndPrintedAsTheFamilyPagePrintsIt()
    {
        string link = """
            { "op": "createOrUpdateChild", "family": "@F1@", "child": "@I1@", "findings": ["F-1"],
              "familyCitations": [{ "source": "@S1@", "page": "Memorial #1", "quay": 1, "commentary": "The index reads Watkin.", "findings": ["F-1"] },
                                  { "source": "@VOID@", "commentary": "The image shows Walter." }] }
            """;

        string markdown = Write(Gladys(), null, Presented(json: Changeset(link)));

        Assert.Contains("**child of Hiram Giedd and Gladys Giedd** [R1]^a^^b^", Section(markdown, "Entry"));
        Assert.Contains("Commentary:\n\n- a. *The index reads Watkin.* [R1]\n- b. *The image shows Walter.*", Section(markdown, "Entry"));
        Assert.Equal("""
            ```text
            Footnote commentary, family @F1@:
              [1] Find a Grave, Memorial #1 — The index reads Watkin.
            Comment citing no source, on family @F1@:
              "The image shows Walter."
            ```
            """.ReplaceLineEndings("\n"), Section(markdown, "As the family page prints it"));
    }

    [Fact]
    public void ANote_IsPrintedAsItsParagraphsAndFootnotes_BesideTheHeldNotes_AndAWithdrawnNoteIsNamed()
    {
        const string notes = """
            { "op": "createOrUpdateNote", "record": "@I1@", "purpose": "biography", "text": "She kept the mill.\n\nShe died at Salem.",
              "citations": [{ "source": "@S1@", "page": "Memorial #1", "quay": 2, "commentary": "Her stone says so.", "findings": ["F-1"] }], "findings": ["F-1"] },
            { "op": "deleteNote", "record": "@I1@", "note": "An old remark." }
            """;

        string markdown = Write(Gladys(), null, Presented(json: Changeset(notes)));

        Assert.Equal("""
            ```text
            Body of Gladys Giedd (@I1@), 2 paragraphs:
              "She kept the mill."
              "She died at Salem."
              [1] Find a Grave, Memorial #1 — Her stone says so.
            Note withdrawn from Gladys Giedd (@I1@): "An old remark."
            ```
            """.ReplaceLineEndings("\n"), Section(markdown, "As the family page prints it"));
        Assert.EndsWith("> She kept the mill.\n\n> **She kept the mill. She died at Salem.** [R1]^a^\n\n> ~~An old remark.~~ (withdrawn)", Section(markdown, "Entry").Split("\n\nCommentary:")[0]);
    }

    [Fact]
    public void TheFamilyPageLines_ArePrintedUnderTheirHeadings_BeforeTheNotes()
    {
        var printed = Presented() with { Printed = [new PrintedBlock("Register sketch, Hiram Giedd (@F1@)", ["His estate was probated."])] };

        Assert.Equal("""
            ```text
            Register sketch, Hiram Giedd (@F1@):
              His estate was probated.
            ```

            The changeset writes no note and no commentary.
            """.ReplaceLineEndings("\n"), Section(Write(printed), "As the family page prints it"));
    }

    [Fact]
    public void AChangesetThatChangesNoFamilyPage_SaysSo() =>
        Assert.StartsWith("No family page gains or rewords a fact.", Section(Write(Presented() with { Printed = [] }), "As the family page prints it"));

    [Fact]
    public void AChangesetThatWritesNoNoteOrCommentary_SaysSo() =>
        Assert.Equal("The changeset writes no note and no commentary.", Section(Write(Presented()), "As the family page prints it"));

    [Fact]
    public void EachClaim_IsARowWithItsRecordsAndGrades()
    {
        const string note = """{ "op": "createOrUpdateNote", "record": "@I1@", "text": "needs independent verification:\nDEAT" }""";

        string claims = Section(Write(Presented(json: Changeset($"{DeathOp}, {note}"))), "Claims");

        Assert.Equal("""
            | # | Claim | Records (QUAY) |
            |---|---|---|
            | C1 | Set DEAT on @I1@: 1 JAN 1900 at Salem | R1 (2) |
            | C2 | Add a note on @I1@: "needs independent verification: DEAT" | — |
            """.ReplaceLineEndings("\n"), claims);
    }

    [Fact]
    public void ACitationThatNamesNoFinding_IsTracedThroughItsOpsFindingsByPage()
    {
        string op = DeathOp.Replace("\"quay\": 2, \"findings\": [\"F-1\"] }", "\"quay\": 2 }");

        Assert.Contains("| C1 | Set DEAT on @I1@: 1 JAN 1900 at Salem | R1 (2) |", Write(Presented(json: Changeset(op))));
    }

    [Fact]
    public void ADescribedOp_ReadsAsProse()
    {
        string ops = """
            { "op": "createOrUpdateSpouse", "person": "@I1@", "spouse": "@NewI1@", "family": "@NewF1@" },
            { "op": "createOrUpdateChild", "family": "@F1@", "child": "@I3@" },
            { "op": "createOrUpdateParent", "person": "@I3@", "role": "father", "parent": "@I2@" },
            { "op": "createOrUpdateCitation", "record": "@I1@", "fact": "BIRT", "match": { "date": "1870" } },
            { "op": "createOrUpdateNote", "record": "@I1@", "note": "old", "text": "new" },
            { "op": "createOrUpdateNote", "record": "@I1@", "text": "later", "after": "He kept the mill." },
            { "op": "deleteChild", "family": "@F1@", "child": "@I4@" },
            { "op": "deleteParent", "person": "@I3@", "role": "mother" },
            { "op": "createOrUpdateVital", "record": "@I1@", "fact": "CENS", "mode": "add", "date": "1900" },
            { "op": "createOrUpdateVital", "record": "@I1@", "fact": "NAME", "value": "Ruth /Giedd/" },
            { "op": "createOrUpdateVital", "record": "@I1@", "fact": "OCCU", "value": "yeoman", "date": "1779", "match": { "value": "yeoman" } },
            { "op": "deleteVital", "record": "@I1@", "fact": "OCCU", "match": { "value": "husbandman" } }
            """;

        string markdown = Write(Presented(json: Changeset(ops, people: """{ "xref": "@NewI1@", "name": "Hiram /Giedd/" }""")));

        Assert.Contains("Link @I1@ to spouse Hiram /Giedd/ (@NewI1@) in @NewF1@", markdown);
        Assert.Contains("Add child @I3@ to @F1@", markdown);
        Assert.Contains("Add father @I2@ to @I3@", markdown);
        Assert.Contains("Cite BIRT on @I1@ (1870)", markdown);
        Assert.Contains("Rewrite a note on @I1@: \"new\"", markdown);
        Assert.Contains("Add a note on @I1@, after \"He kept the mill.\": \"later\"", markdown);
        Assert.Contains("Remove child @I4@ from @F1@", markdown);
        Assert.Contains("Remove the mother of @I3@", markdown);
        Assert.Contains("Add CENS on @I1@: 1900", markdown);
        Assert.Contains("Set NAME on @I1@: Ruth /Giedd/", markdown);
        Assert.Contains("Set OCCU on @I1@: yeoman, 1779", markdown);
        Assert.Contains("Withdraw OCCU on @I1@ (husbandman)", markdown);
        Assert.Contains("**occupation withdrawn (husbandman)**", markdown);
    }

    [Fact]
    public void ARecordCitedByTwoChangesets_IsListedOnce_WithItsVerbatimExtractSourceClassesAndGrades()
    {
        string markdown = Write(Presented("one.changes.json"), Presented("two.changes.json"));

        Assert.Equal("- R1 F-1: Find a Grave, by Volunteers · Memorial #1", Section(markdown, "Records", 1));
        Assert.Equal("- R1 F-1: Find a Grave, by Volunteers · Memorial #1", Section(markdown, "Records", 2));
        Assert.Single(markdown.Split("### R1: F-1").Skip(1));
        Assert.DoesNotContain("### R2", markdown);
        Assert.Contains("""
            ### R1: F-1

            - Source: Find a Grave, by Volunteers · Memorial #1 · derivative, primary · [online](https://example.org/fg) · accessed 2 FEB 2026
            - Claim: DEAT on @I1@: 1 JAN 1900 at Salem: QUAY 2 (class original for this claim)
            - Claim: child @I1@ with @I2@: QUAY 1
            - Graded QUAY 2 for the whole extract

            Verbatim extract:

            > Died 1 Jan 1900.
            > Buried at Salem.
            """.ReplaceLineEndings("\n"), markdown);
    }

    [Fact]
    public void AnOpCitingAFindingTheChangesetDoesNotCarry_FailsNamingTheFile()
    {
        var document = ProposalWriter.Write("p", [Presented("a.changes.json", Changeset(findings: "{ \"id\": \"F-9\", \"item\": 1 }"))]);

        Assert.False(document.Success);
        Assert.Null(document.Markdown);
        Assert.Equal("a.changes.json: operation 1 cites finding F-1, which the changeset does not carry.", Assert.Single(document.Errors));
    }

    [Fact]
    public void AChangesetWithNoFindings_ListsEveryOperationAndSaysNothingBacksIt()
    {
        var markdown = Write(Presented("a.changes.json", """
            { "items": [ { "item": 1, "ops": [
              { "op": "deleteCitation", "record": "@I1@", "fact": "BIRT", "source": "@S1@", "page": "p. 4" },
              { "op": "createOrUpdateSource", "xref": "@S1@", "auth": "" } ] } ] }
            """));

        Assert.Contains("Findings: none.", markdown);
        Assert.Contains("deleteCitation: record @I1@, fact \"BIRT\", source @S1@, page \"p. 4\"", markdown);
        Assert.Contains("createOrUpdateSource: xref @S1@, auth \"\"", markdown);
        Assert.Contains("citation of @S1@ removed from", markdown);
        Assert.Contains("(no findings)", markdown);
    }

    [Fact]
    public void AChangesetThatOnlyEditsASource_SaysNoPersonsEntryChanges()
    {
        var markdown = Write(Presented("a.changes.json", """
            { "items": [ { "item": 1, "ops": [ { "op": "createOrUpdateSource", "xref": "@S1@", "auth": "" } ] } ] }
            """));

        Assert.Contains("No person's entry changes", markdown);
    }

    [Theory]
    [InlineData("{ nope", "is not valid JSON")]
    [InlineData("{ \"findings\": [] }", "has no items to present")]
    public void AChangesetThatCannotBeRead_FailsNamingTheFile(string json, string expected)
    {
        var document = ProposalWriter.Write("p", [Presented("a.changes.json", json)]);

        Assert.Null(document.Markdown);
        Assert.Contains(expected, Assert.Single(document.Errors));
    }

    [Fact]
    public void OneBadChangeset_FailsTheWholeProposalAndEveryBadOneIsReported()
    {
        var document = ProposalWriter.Write("p", [Presented("good.json"), Presented("bad1.json", "{ nope"), Presented("bad2.json", "{}")]);

        Assert.Null(document.Markdown);
        Assert.Equal(2, document.Errors.Count);
        Assert.Contains("bad1.json", document.Errors[0]);
        Assert.Contains("bad2.json", document.Errors[1]);
    }

    [Fact]
    public void TheSameChangesets_GiveTheSameProposal() =>
        Assert.Equal(Write(Gladys(), null, Presented(), Presented("b.json")), Write(Gladys(), null, Presented(), Presented("b.json")));

    // ---- the identity argument ----

    static string Argued(string id, string argument) =>
        Finding.Replace("\"F-1\"", $"\"{id}\"").Replace("\"id\": \"" + id + "\",", $"\"id\": \"{id}\", \"argument\": {argument},");

    static string CitingOps(params string[] ids) =>
        string.Join(", ", ids.Select(id => DeathOp.Replace("\"F-1\"", $"\"{id}\"").Replace("\"fact\": \"DEAT\"", $"\"fact\": \"DEAT{id}\"")));

    static string ArguedChangeset(string[] cited, params string[] findings) =>
        Changeset(CitingOps(cited), string.Join(", ", findings));

    const string FullArgument = """
        { "anchors": ["Born in Salem in 1850.", { "class": "A1", "text": "The record names her husband.", "finding": "F-2" }],
          "identity": "Searched the tree for Gladys Giedd born 1850: three candidates, the runner-up @I9@ at 0.41.",
          "exclusions": [ { "name": "Gladys Giedd", "xref": "@I9@", "fact": "a death in 1801", "finding": "F-7" },
                          { "xref": "@I8@", "contradiction": { "field": "sex", "record": "F", "tree": "M" } } ],
          "cautions": "The census gives 1851.", "difficulty": "medium" }
        """;

    [Fact]
    public void TheIdentity_StatesTheArgumentWithTheRecordsThatStateIt()
    {
        string identity = Section(Write(Presented(json: ArguedChangeset(["F-1"], Argued("F-1", FullArgument), Argued("F-2", "{}")))), "Identity");

        Assert.Equal("""
            #### Why him

            - Born in Salem in 1850. [R1]
            - A1 The record names her husband. [R2]

            #### Why not others

            - Searched the tree for Gladys Giedd born 1850: three candidates, the runner-up @I9@ at 0.41. [R1]
            - Gladys Giedd (@I9@) is excluded by a death in 1801. [finding F-7]
            - @I8@ is excluded by sex: record F, tree M. [R1]

            #### Conflicts and cautions

            - The census gives 1851. [R1]

            #### Difficulty

            medium
            """.ReplaceLineEndings("\n"), identity);
    }

    [Fact]
    public void AnchorsAndCautions_AreStatedOncePerChangeset_HoweverManyFindingsRepeatThem()
    {
        string one = Argued("F-1", """{ "anchors": ["Born in Salem.", "Only on F-1."], "cautions": "Same caution.", "difficulty": "low" }""");
        string two = Argued("F-2", """{ "anchors": ["Born in Salem.", "Only on F-2."], "cautions": "Same caution.", "difficulty": "high" }""");

        string identity = Section(Write(Presented(json: ArguedChangeset(["F-1", "F-2"], one, two))), "Identity");

        Assert.Contains("- Born in Salem. [R1, R2]\n- Only on F-1. [R1]\n- Only on F-2. [R2]\n", identity);
        Assert.Single(identity.Split("- Same caution.").Skip(1));
        Assert.EndsWith("#### Difficulty\n\nhigh", identity);
    }

    [Fact]
    public void AFindingWithoutAnArgument_RendersNoneRecordedAndLowDifficulty()
    {
        string identity = Section(Write(Presented()), "Identity");

        Assert.Contains("#### Why him\n\n(none recorded)\n", identity);
        Assert.Contains("#### Why not others\n\n(none recorded)\n", identity);
        Assert.Contains("#### Conflicts and cautions\n\n(none recorded)\n", identity);
        Assert.EndsWith("#### Difficulty\n\nlow", identity);
    }

    [Fact]
    public void AFindingOnlyCited_ContributesNoArgument()
    {
        string cited = Argued("F-1", """{ "anchors": ["Drafted anchor."], "difficulty": "low" }""");
        string only = Argued("F-2", """{ "anchors": ["Cited-only anchor."], "difficulty": "high" }""").Replace("\"item\": 1, ", "");

        string identity = Section(Write(Presented(json: ArguedChangeset(["F-1"], cited, only))), "Identity");

        Assert.Contains("- Drafted anchor.", identity);
        Assert.DoesNotContain("Cited-only anchor.", identity);
        Assert.EndsWith("#### Difficulty\n\nlow", identity);
    }

    // ---- a fix pass ----

    const string BirthOp = """
        { "op": "createOrUpdateVital", "record": "@I1@", "fact": "BIRT", "date": "1850", "place": "Salem",
          "citations": [{ "source": "@S1@", "page": "Memorial #1", "quay": 1, "findings": ["F-1"] }], "findings": ["F-1"] }
        """;

    static DeniedProposal Denied(string markdown = "# Proposal: W66\n\n## Adjudication\n\n- **deny 1** the death is the burial's date\n") =>
        new("W66.md", markdown, [Presented("old.changes.json", Changeset($"{DeathOp}, {BirthOp}"))]);

    [Fact]
    public void AFixPass_OpensWithTheDenial_AndShowsInFullOnlyTheClaimItChanged()
    {
        string fixedDeath = DeathOp.Replace("1 JAN 1900", "3 JAN 1900").Replace("\"quay\": 2", "\"quay\": 1");

        string markdown = Write(Gladys(), Denied(), Presented("new.changes.json", Changeset($"{fixedDeath}, {BirthOp}")));

        Assert.Contains("This is a fix pass of W66.md", markdown);
        Assert.Equal("""
            Replaces changeset 1 of W66.md, denied: deny 1 the death is the burial's date

            - **Changed C1**: Set DEAT on @I1@: 3 JAN 1900 at Salem: date "1 JAN 1900" → "3 JAN 1900"; R1 QUAY 2 → 1
            - Unchanged since that review, accepted there: C2. They need no re-review.
            """.ReplaceLineEndings("\n"), Section(markdown, "Re-review"));
        Assert.Equal("**GLADYS GIEDD** (@I1@), **d. in Salem, 3 Jan. 1900** [R1].", Section(markdown, "Entry (changed parts only)"));
        string claims = Section(markdown, "Claims");
        Assert.Contains("| C1 | Set DEAT on @I1@: 3 JAN 1900 at Salem | R1 (1) |", claims);
        Assert.DoesNotContain("BIRT", claims);
        Assert.EndsWith("| C2 | unchanged since the denied review | |", claims);
        Assert.Equal("Unchanged since the denied review, which accepted it.", Section(markdown, "Identity"));
    }

    [Fact]
    public void AFixPass_NamesEachClaimAddedAndRemoved()
    {
        const string resi = """{ "op": "createOrUpdateVital", "record": "@I1@", "fact": "RESI", "mode": "add", "date": "1890", "findings": ["F-1"] }""";

        string reReview = Section(Write(null, Denied("# no ruling\n"), Presented("new.changes.json", Changeset($"{DeathOp}, {resi}"))), "Re-review");

        Assert.Equal("""
            Replaces changeset 1 of W66.md, denied: (no ruling found)

            - **Added C2**: Add RESI on @I1@: 1890
            - **Removed**: Set BIRT on @I1@: 1850 at Salem
            - Unchanged since that review, accepted there: C1. They need no re-review.
            """.ReplaceLineEndings("\n"), reReview);
    }

    [Fact]
    public void AChangesetThatSharesNoFindingWithTheDeniedProposal_IsPresentedInFull()
    {
        string other = Finding.Replace("\"F-1\"", "\"F-5\"");

        string markdown = Write(null, Denied(), Presented("new.changes.json", Changeset(DeathOp.Replace("F-1", "F-5"), other)));

        Assert.DoesNotContain("### Re-review", markdown);
        Assert.Contains("### Entry\n", markdown);
    }
}
