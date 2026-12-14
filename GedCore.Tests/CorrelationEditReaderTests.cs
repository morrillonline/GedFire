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
        Assert.Contains("entries[0].status is not a recognized field; accepted fields: id, draft, todos, verdict, argument, target, factEdits, facts, relations, bind, rename, drop, people, notDuplicateOf, settleGaps, openGaps.", errors);
        Assert.Contains("entries[0].bind[\"@NewI_a@\"] must name a tree xref, not \"@NewI_b@\".", errors);
        Assert.Contains("entries[1].drop: an unmatched entry takes only id, draft, todos, verdict; it drafts nothing.", errors);
        Assert.Contains("entries[2] is still marked draft: true; settle its todos, then remove the marker.", errors);
        Assert.Contains("entries[2].factEdits[\"one\"]: the key must be an index into draft.facts.", errors);
        Assert.Contains("entries[2].factEdits[\"one\"].citeOnly must be true, false or null.", errors);
    }

    [Fact]
    public void AMatchWithoutAnArgument_OrWithAnArgumentItsReaderRefuses_IsAFault()
    {
        var (_, errors) = Read("""{ "entries": [ { "id": "F-1", "verdict": "match" }, { "id": "F-2", "verdict": "match", "argument": { "identity": "x" } } ] }""");

        Assert.Contains("entries[0].argument is required: a match carries its identity argument.", errors);
        Assert.Contains(errors, e => e.StartsWith("entries[1].argument.anchors must list at least one anchor"));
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
