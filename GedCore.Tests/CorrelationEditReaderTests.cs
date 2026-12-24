using System.Text.Json;
using GedCore.Correlation;

namespace GedCore.Tests;

public class CorrelationEditReaderTests
{
    const string Argument = """{ "anchors": [ { "class": "A1", "text": "The record names his wife." } ], "identity": "Surveyed." }""";

    static (IReadOnlyList<CorrelationEntry> Entries, IReadOnlyList<string> Errors) Read(string json) =>
        CorrelationEditReader.Read(JsonDocument.Parse(json).RootElement);

    [Fact]
    public void AMatch_IsReadWithEveryChange()
    {
        var (entries, errors) = Read($$"""
            { "entries": [ { "id": "F-1", "verdict": "match", "argument": {{Argument}},
              "target": "@I1@", "factEdits": { "0": { "withdraw": "A misread entry.", "commentary": null } },
              "bind": { "@NewI_a@": "@I2@" }, "rename": { "@NewI_b@": "@NewI_c@" }, "drop": [ "@NewI_d@" ],
              "people": { "@NewI_c@": { "name": "Ada /Thistlewood/" } }, "notDuplicateOf": { "@NewI_c@": [ "@I9@" ] },
              "settleGaps": [ "a gap" ], "openGaps": [ "another" ] } ] }
            """);

        Assert.Empty(errors);
        var entry = Assert.Single(entries);
        Assert.True(entry.IsMatch);
        Assert.Equal(0, Assert.Single(entry.FactEdits).Index);
        Assert.Equal(new XrefPair("@NewI_a@", "@I2@"), Assert.Single(entry.Bind));
        Assert.Equal("Ada /Thistlewood/", Assert.Single(entry.People).Name);
    }

    [Fact]
    public void EveryFault_IsNamedByItsPath()
    {
        var (entries, errors) = Read($$"""
            { "entries": [
              { "id": "F-1", "verdict": "match", "argument": {{Argument}}, "status": "new", "bind": { "@NewI_a@": "@NewI_b@" } },
              { "id": "F-2", "verdict": "unmatched", "drop": [ "@NewI_x@" ] },
              { "id": "F-3", "draft": true, "verdict": "match", "argument": {{Argument}}, "factEdits": { "one": { "citeOnly": "yes" } } }
            ] }
            """);

        Assert.Empty(entries);
        Assert.Contains($"entries[0].status is not a recognized field; accepted fields: {string.Join(", ", CorrelationEditReader.MatchKeys)}.", errors);
        Assert.Contains("entries[0].bind[\"@NewI_a@\"] must name a tree xref, not \"@NewI_b@\".", errors);
        Assert.Contains("entries[1].drop: an unmatched entry takes only id, draft, todos, verdict, reason; it drafts nothing.", errors);
        Assert.Contains("entries[2] is still marked draft: true; settle its todos, then remove the marker.", errors);
        Assert.Contains("entries[2].factEdits[\"one\"]: the key must be an index into draft.facts.", errors);
        Assert.Contains("entries[2].factEdits[\"one\"].citeOnly must be true, false or null.", errors);
    }

    [Fact]
    public void AnExtractEdit_NeedsTheEntrysReason_AndAReplaceAndAReadingThatDiffer()
    {
        var (entries, errors) = Read("""
            { "entries": [ { "id": "F-1", "verdict": "match",
              "extractEdits": [ { "replace": "[?] dwelling", "with": "my dwelling" }, { "replace": "same", "with": "same" }, { "replace": "" , "with": "x" } ] } ] }
            """);

        Assert.Empty(entries);
        Assert.Equal(
            [
                "entries[0].extractEdits[1].with must differ from replace.",
                "entries[0].extractEdits[2] must be {replace, with}: the misread text, which occurs in the extract exactly once, and the reading that replaces it.",
                "entries[0].extractEdits needs the entry's reason, saying why the extract's reading is replaced.",
            ],
            errors);
    }

    [Fact]
    public void AMatchWithoutAnArgument_KeepsTheOneTheFindingHolds_AndAnArgumentItsReaderRefuses_IsAFault()
    {
        var (_, errors) = Read("""{ "entries": [ { "id": "F-1", "verdict": "match" }, { "id": "F-2", "verdict": "match", "argument": { "identity": "x" } } ] }""");

        Assert.DoesNotContain(errors, e => e.StartsWith("entries[0]"));
        Assert.Contains(errors, e => e.StartsWith("entries[1].argument.anchors must list at least one anchor"));
    }

    [Fact]
    public void ACorrection_IsReadWithItsGradesSourceExtractArgumentEditsAndReason()
    {
        var (entries, errors) = Read("""
            { "entries": [ { "id": "F-1", "verdict": "match", "reason": "The image shows 1799.",
              "factEdits": { "0": { "quay": 2, "class": "derivative", "information": null, "excerpt": "born 1799", "date": "1799", "place": null, "value": "yeoman", "record": "@I2@" } },
              "source": { "class": "image copy", "locator": "p. 4", "accessed": null, "ref": "@S1@" },
              "extract": "Born 1799 at Larkspur.",
              "argumentEdits": { "anchors": { "0": { "class": "A1", "text": "The record names his wife." }, "1": null }, "addAnchors": [ "Born at Larkspur." ],
                                 "exclusions": { "0": null }, "addExclusions": [ { "xref": "@I9@", "fact": "died in 1790" } ],
                                 "identity": "Surveyed again.", "cautions": null, "difficulty": "high" } } ] }
            """);

        Assert.Empty(errors);
        var entry = Assert.Single(entries);
        Assert.Equal("The image shows 1799.", entry.Reason);
        Assert.Equal(2, Assert.Single(entry.FactEdits).Changes!["quay"]!.GetValue<int>());
        Assert.Equal("image copy", entry.Source!["class"]!.GetValue<string>());
        Assert.Equal("Born 1799 at Larkspur.", entry.Extract);
        Assert.Equal([0, 1], entry.ArgumentEdits!.Anchors.Select(a => a.Index));
        Assert.Null(entry.ArgumentEdits.Anchors[1].Value);
        Assert.Single(entry.ArgumentEdits.AddExclusions);
        Assert.Equal(["identity", "cautions", "difficulty"], entry.ArgumentEdits.Fields.Select(f => f.Key));
    }

    [Fact]
    public void ACorrectionsFaults_AreNamedByPath()
    {
        var (entries, errors) = Read($$"""
            { "entries": [ { "id": "F-1", "verdict": "match", "reason": "two\nlines", "argument": {{Argument}},
              "factEdits": { "0": { "quay": 4, "record": null, "class": "copy" } },
              "source": { "name": null, "publisher": "A. Writer" },
              "argumentEdits": { "anchors": { "first": "x", "0": { "class": "A9", "text": "x" } }, "addExclusions": [ { "name": "No xref" } ], "identity": null } } ] }
            """);

        Assert.Empty(entries);
        Assert.Contains("entries[0].reason must be one line of text, with no line break.", errors);
        Assert.Contains("entries[0].factEdits[\"0\"].quay must be an integer from 0 to 3, or null to remove it.", errors);
        Assert.Contains("entries[0].factEdits[\"0\"].record must be an xref such as \"@I1@\"; it cannot be removed.", errors);
        Assert.Contains(errors, e => e.StartsWith("entries[0].factEdits[\"0\"].class must be one of original, image copy"));
        Assert.Contains("entries[0].source.name must be a non-blank string; it cannot be removed.", errors);
        Assert.Contains(errors, e => e.StartsWith("entries[0].source.publisher is not a recognized field; accepted fields: class, information, author, publication, locator, accessed, itemUrl, itemTitle, name, ref"));
        Assert.Contains("entries[0].argumentEdits.anchors[\"first\"]: the key must be an index into argument.anchors.", errors);
        Assert.Contains("entries[0].argumentEdits.anchors[\"0\"].class must be one of A1, A2, A3, A4.", errors);
        Assert.Contains("entries[0].argumentEdits.addExclusions[0].xref is required.", errors);
        Assert.Contains("entries[0].argumentEdits.identity must be one line saying how the identity was resolved; it cannot be removed.", errors);
        Assert.Contains(errors, e => e.StartsWith("entries[0]: give argument, which restates the whole argument, or argumentEdits"));
    }

    [Fact]
    public void FactsAndRelations_AreHeldToTheFindingsOwnShapes()
    {
        var (_, errors) = Read($$"""
            { "entries": [ { "id": "F-1", "verdict": "match", "argument": {{Argument}},
              "facts": [ { "record": "@I1@", "fact": "BIRT", "date": "1799" } ],
              "relations": [ { "kind": "spouse", "person": "@I1@", "quay": 2 } ] } ] }
            """);

        Assert.Contains(errors, e => e.StartsWith("entries[0].facts[0].quay is required"));
        Assert.Contains(errors, e => e.StartsWith("entries[0].relations[0].spouse is required"));
    }

    [Fact]
    public void AnIdInTwoEntries_IsAFault()
    {
        var (_, errors) = Read("""{ "entries": [ { "id": "F-1", "verdict": "unmatched" }, { "id": "F-1", "verdict": "unmatched" } ] }""");

        Assert.Contains("entries[1].id F-1 appears in more than one entry.", errors);
    }

    [Fact]
    public void CommentariesTheEntryWrites_AreListedByPath()
    {
        var (entries, _) = Read($$"""
            { "entries": [ { "id": "F-1", "verdict": "match", "argument": {{Argument}},
              "factEdits": { "2": { "commentary": "Read from the margin." } },
              "facts": [ { "record": "@I1@", "fact": "BIRT", "date": "1799", "quay": 1, "cites": [ { "finding": "F-2", "quay": 1, "commentary": "The stone agrees." } ] } ] } ] }
            """);

        Assert.Equal(
            ["F-1.factEdits[\"2\"].commentary", "F-1.facts[0].cites[0].commentary"],
            entries[0].Commentaries("F-1").Select(c => c.Path));
    }
}
