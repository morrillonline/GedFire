using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Correlation;
using GedCore.Drafting;

namespace GedCore.Tests;

public class FindingEditorTests
{
    sealed class Tree(params string[] people) : IPersonNames, IRecordHistory
    {
        public Dictionary<(string Record, string Tag), ExistingFact> Facts { get; } = [];
        public string? PersonName(string xref) => people.Contains(xref) ? "Ezra /Quillfeather/" : null;
        public IReadOnlyList<ExistingFact> FactsOn(string record, string tag) => Facts.TryGetValue((record, tag), out var fact) ? [fact] : [];
        public IReadOnlyList<string> NotesOn(string record) => [];
    }

    const string Argument = """{ "anchors": [ { "class": "A1", "text": "The record names his wife." } ], "identity": "Surveyed." }""";

    static CorrelationEntry Entry(string body)
    {
        var (entries, errors) = CorrelationEditReader.Read(JsonDocument.Parse(
            $$"""{ "entries": [ { "id": "F-1", "verdict": "match", "argument": {{Argument}}{{body}} } ] }""").RootElement);
        Assert.Empty(errors);
        return entries[0];
    }

    static JsonObject Finding(string draft, string gaps = "[]") => JsonNode.Parse($$"""
        { "draft": { "id": "F-1", "target": { "xref": "@I1@" }, {{draft}} }, "draftGaps": {{gaps}},
          "record": { "persons": [ { "name": "Ada Thistlewood", "placeholder": "@NewI_a@" } ] }, "meta": { "kept": true } }
        """)!.AsObject();

    static IReadOnlyList<string> Apply(JsonObject file, CorrelationEntry entry, Tree? tree = null)
    {
        tree ??= new Tree("@I1@", "@I2@");
        return new FindingEditor(tree, tree).Apply(file, entry).Faults;
    }

    [Fact]
    public void ARenameOntoAPlaceholderTheDraftDeclares_MergesTheDeclarations_AndTheRecordPersonAndGapFollow()
    {
        var file = Finding("""
            "people": [ { "xref": "@NewI_a@", "name": "A /Thistlewood/" }, { "xref": "@NewI_b@", "name": "Ada /Thistlewood/" } ],
            "facts": [ { "record": "@NewI_a@", "fact": "BIRT", "date": "1820", "quay": 2 } ]
            """, """[ "need the baptism of @NewI_a@" ]""");

        Assert.Empty(Apply(file, Entry(""", "rename": { "@NewI_a@": "@NewI_b@" }""")));

        Assert.Equal("@NewI_b@", Assert.Single(file["draft"]!["people"]!.AsArray())!["xref"]!.GetValue<string>());
        Assert.Equal("@NewI_b@", file["draft"]!["facts"]![0]!["record"]!.GetValue<string>());
        Assert.Equal("@NewI_b@", file["record"]!["persons"]![0]!["placeholder"]!.GetValue<string>());
        Assert.Equal("need the baptism of @NewI_b@", file["draftGaps"]![0]!.GetValue<string>());
    }

    [Fact]
    public void ARelationForALinkTheDraftHolds_AddsItsNewCitesAndReplacesItsCommentary_AndAHeldFactIsNotAddedTwice()
    {
        const string Fact = """{ "record": "@I1@", "fact": "CENS", "date": "1850", "quay": 2 }""";
        var file = Finding($$"""
            "facts": [ {{Fact}} ],
            "relations": [ { "kind": "spouse", "person": "@I1@", "spouse": "@I2@", "family": "@NewF_1@", "quay": 2, "commentary": "Old.", "cites": [ { "finding": "F-2", "quay": 1 } ] } ]
            """);

        Assert.Empty(Apply(file, Entry($$"""
            , "facts": [ {{Fact}} ],
              "relations": [ { "kind": "spouse", "person": "@I1@", "spouse": "@I2@", "family": "@NewF_1@", "quay": 2, "commentary": "New.", "cites": [ { "finding": "F-2", "quay": 1 }, { "finding": "F-3", "quay": 2 } ] } ]
            """)));

        Assert.Single(file["draft"]!["facts"]!.AsArray());
        var link = Assert.Single(file["draft"]!["relations"]!.AsArray())!;
        Assert.Equal("New.", link["commentary"]!.GetValue<string>());
        Assert.Equal(2, link["cites"]!.AsArray().Count);
    }

    [Fact]
    public void FactEdits_SetOrRemoveFieldsByIndexAsRead_AndAMissingIndexIsAFault()
    {
        var file = Finding("""
            "facts": [ { "record": "@I1@", "fact": "BIRT", "date": "1799", "quay": 1, "commentary": "Stale." } ]
            """);

        var faults = Apply(file, Entry(""", "factEdits": { "0": { "commentary": null, "replaceHeld": "The register is the original." }, "3": { "citeOnly": true } }"""));

        var fact = file["draft"]!["facts"]![0]!;
        Assert.Null(fact["commentary"]);
        Assert.Equal("The register is the original.", fact["replaceHeld"]!.GetValue<string>());
        Assert.Equal(["F-1: factEdits[\"3\"]: draft.facts has no fact 3."], faults);
    }

    [Fact]
    public void ALeadOnANewPerson_AlwaysAddsAGap_AndOneTheTreeCovers_AddsNone()
    {
        var tree = new Tree("@I1@") { Facts = { [("@I1@", "BIRT")] = new ExistingFact("12 MAR 1799", "Larkspur, Fictional County, USA", []) } };
        var file = Finding("""
            "people": [ { "xref": "@NewI_a@", "name": "Ada /Thistlewood/" } ],
            "facts": [
              { "record": "@I1@", "fact": "BIRT", "date": "MAR 1799", "place": "Larkspur", "quay": 0 },
              { "record": "@NewI_a@", "fact": "BIRT", "date": "1820", "quay": 0 }
            ]
            """);

        Assert.Empty(Apply(file, Entry(""), tree));

        var gap = Assert.Single(file["draftGaps"]!.AsArray())!.GetValue<string>();
        Assert.StartsWith("lead: BIRT on @NewI_a@ is graded QUAY 0", gap);
    }

    [Fact]
    public void GapsAndPeopleAndNotDuplicateOf_TheFindingDoesNotHold_AreFaults()
    {
        var file = Finding("""
            "people": [ { "xref": "@NewI_a@", "name": "Ada /Thistlewood/" } ]
            """);

        var faults = Apply(file, Entry("""
            , "settleGaps": [ "no such gap" ], "people": { "@NewI_z@": { "name": "Zed /Thistlewood/" } }, "notDuplicateOf": { "@NewI_a@": [ "@I2@" ] }
            """));

        Assert.Contains("F-1: settleGaps names a gap the finding does not hold: \"no such gap\".", faults);
        Assert.Contains("F-1: people @NewI_z@: not a new person in draft.people; to create one, give both name and sex.", faults);
        Assert.Contains("F-1: notDuplicateOf @NewI_a@: no spouse, child or parent relation creates this person.", faults);
    }

    [Fact]
    public void AFactAndRelationTheEntryAdds_NameABoundPlaceholderByItsTreeXref_AndAReRunAddsNeitherAgain()
    {
        var file = Finding("""
            "people": [ { "xref": "@NewI_a@", "name": "Ada /Thistlewood/", "sex": "F" } ],
            "facts": [ { "record": "@I1@", "fact": "CENS", "date": "1850", "quay": 2 } ]
            """);
        var entry = Entry("""
            , "bind": { "@NewI_a@": "@I2@" },
              "facts": [ { "record": "@NewI_a@", "fact": "DEAT", "date": "1860", "quay": 2 } ],
              "relations": [ { "kind": "spouse", "person": "@I1@", "spouse": "@NewI_a@", "family": "@NewF_1@", "quay": 2 } ]
            """);

        Assert.Empty(Apply(file, entry));
        string first = file.ToJsonString();
        Assert.Empty(Apply(file, entry));

        Assert.Equal(first, file.ToJsonString());
        Assert.DoesNotContain("@NewI_a@", file["draft"]!.ToJsonString());
        Assert.Equal("@I2@", file["draft"]!["relations"]![0]!["spouse"]!.GetValue<string>());
    }

    [Fact]
    public void AReRunWithFactEditsAfterADrop_IsAFault_BecauseTheDropMayHaveMovedTheIndexes()
    {
        var file = Finding("""
            "people": [ { "xref": "@NewI_a@", "name": "Ada /Thistlewood/", "sex": "F" } ],
            "facts": [ { "record": "@NewI_a@", "fact": "BIRT", "date": "1820", "quay": 2 }, { "record": "@I1@", "fact": "CENS", "date": "1850", "quay": 2 } ]
            """);
        var entry = Entry(""", "drop": [ "@NewI_a@" ], "factEdits": { "1": { "commentary": "Enumerated twice." } }""");
        Assert.Empty(Apply(file, entry));

        var faults = Apply(file, entry);

        Assert.StartsWith("F-1: factEdits name draft.facts by index, and the drop applied when this finding was correlated", Assert.Single(faults));
    }

    [Fact]
    public void AnUnmatchedVerdict_RemovesTheArgument_AndPutsTheVerdictBeforeMeta()
    {
        var file = Finding("\"facts\": []");
        file.Insert(1, "argument", JsonNode.Parse(Argument));
        var (entries, _) = CorrelationEditReader.Read(JsonDocument.Parse("""{ "entries": [ { "id": "F-1", "verdict": "unmatched" } ] }""").RootElement);

        Apply(file, entries[0]);

        Assert.Null(file["argument"]);
        Assert.Equal(["draft", "draftGaps", "record", "verdict", "meta"], file.Select(p => p.Key));
    }
}
