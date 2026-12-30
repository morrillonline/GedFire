using System.Text;
using System.Text.Json;
using GedCore.Apply;
using GedCore.Drafting;
using GedCore.Ged70;
using GedFire.Gen;
using GedFire.Mcp;
using static GedCore.Tests.DraftTestSupport;

namespace GedCore.Tests;

/// <summary>Removals, merges and corrections a finding asks for: drafted from the tree, then applied to it.</summary>
public class RemovalDraftingTests
{
    private const string Tree =
        "0 HEAD\n1 GEDC\n2 VERS 7.0\n" +
        "0 @I1@ INDI\n1 NAME Mercy /Ash/\n2 NOTE She kept the mill.\n3 SOUR @S1@\n4 PAGE n. 1\n1 SEX F\n" +
        "1 BIRT\n2 DATE 1795\n2 SOUR @S1@\n3 PAGE p. 1\n2 SOUR @S1@\n3 PAGE p. 2\n3 DATA\n4 TEXT born at the mill\n1 FAMS @F1@\n" +
        "0 @I2@ INDI\n1 NAME Seth /Cole/\n1 SEX M\n1 FAMS @F1@\n" +
        "0 @I3@ INDI\n1 NAME Ruth /Cole/\n" +
        "0 @I4@ INDI\n1 NAME Ruth /Coles/\n" +
        "0 @F1@ FAM\n1 WIFE @I1@\n1 HUSB @I2@\n1 SOUR @S1@\n2 PAGE f. 1\n1 MARR Y\n2 SOUR @S1@\n3 PAGE f. 1\n" +
        "0 @S1@ SOUR\n1 AUTH Wrong Author\n1 TITL Town book\n0 TRLR\n";

    private static (DraftResult Draft, GedDocument? Applied) Run(string claims)
    {
        var (findings, errors) = DraftFindingReader.Read(JsonDocument.Parse($$"""
            [ { "id": "F-1", "extract": "The town book.", "target": { "xref": "@I1@" },
                "source": { "name": "Town book", "locator": "p. 9", "class": "original", "information": "primary" }, {{claims}} } ]
            """).RootElement);
        Assert.Empty(errors);
        var draft = new ChangesetDrafter(new ModelDraftLookup(ModelBuilder.Build(Ged70Parser.Parse(Tree)))).Draft(findings);
        if (!draft.Success || Ops(draft).Length == 0) return (draft, null);

        var applied = ChangesetApplier.Run(Encoding.UTF8.GetBytes(Tree), Changeset.Parse(draft.Changeset!.ToJsonString()), [1], dryRun: false);
        Assert.True(applied.Success, string.Join("; ", applied.Errors));
        return (draft, Ged70Parser.Read(new MemoryStream(applied.OutputBytes!)));
    }

    private static IEnumerable<string> Pages(GedRecord structure) =>
        structure.ChildrenByTag("SOUR").Select(s => s.FirstChild("PAGE")!.Value);

    [Theory]
    [InlineData("\"kind\": \"unlink-spouse\", \"person\": \"@I1@\", \"spouse\": \"@I2@\", \"family\": \"@F1@\"", "deleteSpouse")]
    [InlineData("\"kind\": \"delete-family\", \"family\": \"@F1@\"", "deleteFamily")]
    [InlineData("\"kind\": \"delete-person\", \"person\": \"@I3@\"", "deletePerson")]
    [InlineData("\"kind\": \"merge\", \"survivor\": \"@I3@\", \"duplicate\": \"@I4@\", \"facts\": [ { \"fact\": \"NAME\", \"keep\": \"survivor\" } ]", "mergePerson")]
    public void ARemovalRelation_IsDraftedAndLeftOpenForReview(string relation, string op)
    {
        var (draft, applied) = Run($$"""
            "relations": [ { {{relation}} } ]
            """);

        Assert.Equal(op, Verb(Assert.Single(Ops(draft))));
        Assert.Contains(draft.Decisions, d => d.Kind == DraftDecisionKinds.Open);
        Assert.NotNull(applied);
    }

    [Theory]
    [InlineData("\"kind\": \"delete-family\", \"family\": \"@F9@\"")]
    [InlineData("\"kind\": \"delete-person\", \"person\": \"@I9@\"")]
    [InlineData("\"kind\": \"merge\", \"survivor\": \"@I3@\", \"duplicate\": \"@F1@\"")]
    [InlineData("\"kind\": \"unlink-spouse\", \"person\": \"@I1@\", \"spouse\": \"@I3@\", \"family\": \"@F1@\"")]
    public void ARemovalOfWhatTheTreeDoesNotHold_IsRefused(string relation)
    {
        var (draft, _) = Run($$"""
            "relations": [ { {{relation}} } ]
            """);

        Assert.False(draft.Success);
    }

    [Fact]
    public void WordsOfACitationsText_AreCorrected_AndTheRestKept()
    {
        var (_, applied) = Run("""
            "corrections": [ { "kind": "correct-text", "reason": "Misread.", "record": "@I1@", "fact": "BIRT", "source": "@S1@", "oldText": "mill", "newText": "manse" } ]
            """);

        var citation = applied!.ByXref["@I1@"].FirstChild("BIRT")!.ChildrenByTag("SOUR").Single(s => s.FirstChild("PAGE")!.Value == "p. 2");
        Assert.Equal("born at the manse", citation.FirstChild("DATA")!.FirstChild("TEXT")!.Value);
    }

    [Fact]
    public void ADroppedCitation_IsNotStatedAgainByTheSameOp()
    {
        var (draft, _) = Run("""
            "facts": [ { "record": "@I1@", "fact": "BIRT", "date": "1795", "quay": 2, "replacedCitations": "drop" } ]
            """);

        Assert.Equal(["p. 9"], Assert.Single(Ops(draft)).GetProperty("citations").EnumerateArray().Select(c => c.GetProperty("page").GetString()));
    }

    [Fact]
    public void AFactsCitation_IsRemovedByPage()
    {
        var (_, applied) = Run("""
            "corrections": [ { "kind": "remove-citation", "reason": "Misread.", "record": "@I1@", "fact": "BIRT", "source": "@S1@", "page": "p. 2" } ]
            """);

        Assert.Equal(["p. 1"], Pages(applied!.ByXref["@I1@"].FirstChild("BIRT")!));
    }

    [Fact]
    public void AFamilysOwnCitation_IsRemoved_AndItsMarriageKeepsItsOwn()
    {
        var (_, applied) = Run("""
            "corrections": [ { "kind": "remove-citation", "reason": "Printed twice.", "record": "@F1@", "recordLevel": true, "source": "@S1@", "page": "f. 1" } ]
            """);

        var family = applied!.ByXref["@F1@"];
        Assert.Empty(family.ChildrenByTag("SOUR"));
        Assert.Equal(["f. 1"], Pages(family.FirstChild("MARR")!));
    }

    [Fact]
    public void ACommentary_GoesOnTheHeldCitationOfANoteNamedByItsOpening()
    {
        var (_, applied) = Run("""
            "corrections": [ { "kind": "comment-citation", "reason": "Say who wrote it.", "record": "@I1@", "fact": "NAME", "note": "She kept",
                               "source": "@S1@", "page": "n. 1", "commentary": "A neighbour wrote this." } ]
            """);

        var citation = applied!.ByXref["@I1@"].FirstChild("NAME")!.FirstChild("NOTE")!.FirstChild("SOUR")!;
        Assert.Equal("A neighbour wrote this.", citation.FirstChild("NOTE")!.Value);
    }

    [Fact]
    public void ACorrectionOfACitationNotHeld_DraftsNothing()
    {
        var (draft, _) = Run("""
            "corrections": [ { "kind": "remove-citation", "reason": "Misread.", "record": "@I1@", "fact": "BIRT", "source": "@S1@", "page": "p. 7" } ]
            """);

        Assert.DoesNotContain(draft.Changeset is null ? [] : Ops(draft), o => Verb(o) == "deleteCitation");
        Assert.Contains(draft.Decisions, d => d.Detail.Contains("holds no such citation"));
    }

    [Fact]
    public void ASourcesAuthor_IsRemovedForEveryCitation()
    {
        var (_, applied) = Run("""
            "corrections": [ { "kind": "correct-source", "reason": "The book names none.", "source": "@S1@", "author": "" } ]
            """);

        Assert.Null(applied!.ByXref["@S1@"].FirstChild("AUTH"));
    }
}
