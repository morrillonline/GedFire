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
    public void AnExtractEdit_ReplacesASpanThatOccursOnce_FaultsOnOneThatOccursTwice_AndOnARerunCountsTheReadingAsApplied()
    {
        var file = Finding("""
            "extract": "Ezra of [?] dwelling, farmer.", "facts": [ { "record": "@I1@", "fact": "OCCU", "value": "farmer", "quay": 2 } ]
            """);
        var entry = Entry(""", "reason": "The image reads my.", "extractEdits": [ { "replace": "[?] dwelling", "with": "my dwelling" } ]""");

        Assert.Empty(Apply(file, entry));
        Assert.Empty(Apply(file, entry));
        Assert.Equal("Ezra of my dwelling, farmer.", file["draft"]!["extract"]!.GetValue<string>());

        var widened = Finding("""
            "extract": "Mary Ann Smith, farmer.", "facts": [ { "record": "@I1@", "fact": "OCCU", "value": "farmer", "quay": 2 } ]
            """);
        var widen = Entry(""", "reason": "The image reads Anne.", "extractEdits": [ { "replace": "Mary Ann", "with": "Mary Anne" } ]""");
        Assert.Empty(Apply(widened, widen));
        Assert.Empty(Apply(widened, widen));
        Assert.Equal("Mary Anne Smith, farmer.", widened["draft"]!["extract"]!.GetValue<string>());

        var twice = Finding("""
            "extract": "Ezra [?], [?].", "facts": [ { "record": "@I1@", "fact": "OCCU", "value": "farmer", "quay": 2 } ]
            """);
        Assert.Equal(
            ["F-1: extractEdits: \"[?]\" occurs 2 times in the extract; replace names text that occurs exactly once, so give enough of it to be unique."],
            Apply(twice, Entry(""", "reason": "Read.", "extractEdits": [ { "replace": "[?]", "with": "my" } ]""")));
    }

    [Fact]
    public void AFactEditOfNull_RemovesTheFact_AndARelationEdit_SetsItsAndItsCitesCommentary()
    {
        var file = Finding("""
            "facts": [ { "record": "@I1@", "fact": "CENS", "date": "1850", "quay": 2 }, { "record": "@I1@", "fact": "OCCU", "value": "farmer", "quay": 2 } ],
            "relations": [ { "kind": "spouse", "person": "@I1@", "spouse": "@I2@", "family": "@F1@", "quay": 2, "cites": [ { "finding": "F-2", "quay": 2 } ] } ]
            """);

        Assert.Empty(Apply(file, Entry("""
            , "factEdits": { "0": null }, "relationEdits": { "0": { "commentary": "Named as his wife.", "cites": { "0": { "commentary": "The second register agrees." } } } }
            """)));

        Assert.Equal(["OCCU"], file["draft"]!["facts"]!.AsArray().Select(f => f!["fact"]!.GetValue<string>()));
        var relation = file["draft"]!["relations"]![0]!;
        Assert.Equal("Named as his wife.", relation["commentary"]!.GetValue<string>());
        Assert.Equal("The second register agrees.", relation["cites"]![0]!["commentary"]!.GetValue<string>());
    }

    [Fact]
    public void ARelationEditOfNull_RemovesTheRelation()
    {
        var file = Finding("""
            "relations": [ { "kind": "spouse", "person": "@I1@", "spouse": "@I2@", "family": "@F1@", "quay": 3 },
                           { "kind": "child", "child": "@I2@", "family": "@F2@", "quay": 2 } ]
            """);

        Assert.Empty(Apply(file, Entry("""
            , "relationEdits": { "0": null }
            """)));

        Assert.Equal(["child"], file["draft"]!["relations"]!.AsArray().Select(r => r!["kind"]!.GetValue<string>()));
    }

    [Fact]
    public void ARelationEdit_RegradesTheLink()
    {
        var file = Finding("""
            "relations": [ { "kind": "spouse", "person": "@I1@", "spouse": "@I2@", "family": "@F1@", "quay": 3 } ]
            """);

        Assert.Empty(Apply(file, Entry("""
            , "relationEdits": { "0": { "quay": 2 } }
            """)));

        Assert.Equal(2, file["draft"]!["relations"]![0]!["quay"]!.GetValue<int>());
    }

    [Fact]
    public void ARelationOrCiteEditByAnIndexTheDraftLacks_IsAFault()
    {
        var file = Finding("""
            "facts": [ { "record": "@I1@", "fact": "OCCU", "value": "farmer", "quay": 2 } ]
            """);

        var faults = Apply(file, Entry("""
            , "relationEdits": { "2": { "commentary": "x" } }, "factEdits": { "0": { "cites": { "1": { "commentary": "y" } } } }
            """));

        Assert.Equal(
            ["F-1: factEdits[\"0\"].cites[\"1\"]: it has no cite 1.", "F-1: relationEdits[\"2\"]: draft.relations has no relation 2."],
            faults);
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

        Assert.StartsWith("F-1: factEdits and relationEdits name draft.facts and draft.relations by index, and the drop applied when this finding was correlated", Assert.Single(faults));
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

    // ---- a correction after review ----

    static CorrelationEntry Correction(string body)
    {
        var (entries, errors) = CorrelationEditReader.Read(JsonDocument.Parse($$"""{ "entries": [ { "id": "F-1", "verdict": "match"{{body}} } ] }""").RootElement);
        Assert.Empty(errors);
        return entries[0];
    }

    const string HeldArgument = """
        { "anchors": [ "Born at Larkspur.", { "class": "A1", "text": "The record names his wife." } ], "identity": "Surveyed.",
          "exclusions": [ { "xref": "@I9@", "fact": "died in 1790" } ], "cautions": "The census gives 1800.", "difficulty": "low" }
        """;

    static JsonObject Correlated(string draft)
    {
        var file = Finding(draft);
        file.Insert(1, "argument", JsonNode.Parse(HeldArgument));
        file.Insert(2, "verdict", "match");
        return file;
    }

    const string GradedFact = """
        "extract": "Born 1799 … at Larkspur.", "source": { "name": "Fictional Register", "locator": "p. 3", "accessed": "2026", "class": "derivative", "information": "primary" },
        "facts": [ { "record": "@I1@", "fact": "BIRT", "date": "1789", "quay": 3 } ]
        """;

    [Fact]
    public void ACorrection_RegradesAndCorrectsAFact_CorrectsTheSource_AndChangesOnlyTheNamedPartsOfTheArgument()
    {
        var file = Correlated(GradedFact);

        var faults = Apply(file, Correction("""
            , "factEdits": { "0": { "quay": 2, "date": "1799" } }, "source": { "class": "image copy", "accessed": null },
              "argumentEdits": { "anchors": { "0": null, "1": { "class": "A2", "text": "The household is his." } }, "addAnchors": [ "Named for his grandfather." ],
                                 "exclusions": { "0": null }, "cautions": null, "difficulty": "medium" }
            """));

        Assert.Empty(faults);
        Assert.Equal("""{"record":"@I1@","fact":"BIRT","date":"1799","quay":2}""", file["draft"]!["facts"]![0]!.ToJsonString());
        Assert.Equal("image copy", file["draft"]!["source"]!["class"]!.GetValue<string>());
        Assert.Null(file["draft"]!["source"]!["accessed"]);
        Assert.Equal(
            """{"anchors":[{"class":"A2","text":"The household is his."},"Named for his grandfather."],"identity":"Surveyed.","difficulty":"medium"}""",
            file["argument"]!.ToJsonString());
    }

    [Fact]
    public void AnExtract_IsCorrectedOnlyByAddingText()
    {
        var grown = Correlated(GradedFact);
        var shrunk = Correlated(GradedFact);

        var added = Apply(grown, Correction(""", "extract": "Ezra, son of Amos. Born 1799 in the spring at Larkspur." """));
        var dropped = Apply(shrunk, Correction(""", "extract": "Born 1799 in the spring." """));

        Assert.Empty(added);
        Assert.Equal("Ezra, son of Amos. Born 1799 in the spring at Larkspur.", grown["draft"]!["extract"]!.GetValue<string>());
        Assert.Equal(["F-1: extract drops text the finding holds, and an extract is corrected only by adding to it: \"at Larkspur.\"."], dropped);
        Assert.Equal("Born 1799 … at Larkspur.", shrunk["draft"]!["extract"]!.GetValue<string>());
    }

    [Fact]
    public void AnArgumentEditThatLeavesNoAnchor_OrNamesAnEntryTheArgumentLacks_IsAFault()
    {
        var faults = Apply(Correlated(GradedFact), Correction(""", "argumentEdits": { "anchors": { "0": null, "1": null, "5": null }, "exclusions": { "2": null } }"""));

        Assert.Contains("F-1: argumentEdits.anchors[\"5\"]: argument.anchors has no entry 5.", faults);
        Assert.Contains("F-1: argumentEdits.exclusions[\"2\"]: argument.exclusions has no entry 2.", faults);
        Assert.Contains(faults, f => f.StartsWith("F-1: argument.anchors must list at least one anchor"));
    }

    [Fact]
    public void AMatchThatGivesNoArgument_OnAFindingThatHoldsNone_IsAFault_AndOnOneThatDoes_KeepsIt()
    {
        var held = Correlated(GradedFact);

        var none = Apply(Finding(GradedFact), Correction(""));
        var kept = Apply(held, Correction(""));

        Assert.Equal(["F-1: the finding holds no argument, so the entry must give one: a match carries its identity argument."], none);
        Assert.Empty(kept);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(HeldArgument), held["argument"]));
    }

    [Fact]
    public void ACorrection_SetsTheSourcesAuthor_AndNullRemovesIt()
    {
        var file = Correlated(GradedFact);

        Assert.Empty(Apply(file, Correction(""", "source": { "author": "Ada Writer" } """)));
        Assert.Equal("Ada Writer", file["draft"]!["source"]!["author"]!.GetValue<string>());

        Assert.Empty(Apply(file, Correction(""", "source": { "author": null } """)));
        Assert.False(file["draft"]!["source"]!.AsObject().ContainsKey("author"));
    }
}
