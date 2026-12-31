using GedCore.Ged70;

namespace GedCore.Tests;

/// <summary>
/// Every structure the file can hold, and the op that creates, updates and deletes it.
/// </summary>
public class CompletenessTests : ApplyTestBase
{
    // @I1@ holds one of everything; @I2@, @F2@ and @S2@ are bare, for the ops that create.
    private static readonly string[] Lines =
    [
        "0 HEAD", "1 GEDC", "2 VERS 7.0", "1 DEST Here", "1 SCHMA", "2 TAG _NICK https://example.org/nick",
        "0 @I1@ INDI",
        "1 NAME Mercy /Ash/", "2 GIVN Mercy", "2 NOTE Name note.", "3 MIME text/html",
        "1 SEX F",
        "1 BIRT", "2 DATE 2 MAR 1795", "2 PLAC Salem",
        "2 SOUR @S1@", "3 PAGE p. 1", "3 DATA", "4 TEXT held text", "3 QUAY 1", "3 NOTE held comment",
        "1 OCCU weaver", "2 TYPE craft", "2 SOUR @S1@", "2 NOTE Trade note.", "3 MIME text/plain",
        "1 NOTE Old note.", "2 SOUR @S1@", "3 PAGE n. 1", "3 OBJE @M1@",
        "1 SNOTE @N1@",
        "1 OBJE @M2@", "2 TITL Link title",
        "1 FAMS @F1@", "1 FAMS @F2@", "1 ASSO @I3@", "2 ROLE FRIEND", "1 ALIA @I2@", "1 RESN PRIVACY", "1 _NICK Mercy",
        "0 @I2@ INDI", "1 NAME Aaron /Ash/", "1 SEX M",
        "0 @I3@ INDI", "1 NAME Seth /Cole/", "1 SEX M", "1 FAMS @F1@",
        "0 @I4@ INDI", "1 NAME Ruth /Cole/", "1 FAMC @F1@", "2 PEDI BIRTH",
        "0 @F1@ FAM", "1 HUSB @I3@", "2 PHRASE Held partner phrase", "1 WIFE @I1@", "1 CHIL @I4@", "2 PHRASE Held child phrase", "1 MARR", "2 DATE 1815", "1 SOUR @S1@", "2 PAGE f. 1", "2 PAGE f. 1", "1 NOTE Family note.",
        "0 @F2@ FAM", "1 WIFE @I1@",
        "0 @S1@ SOUR", "1 AUTH A. Author", "1 TITL Held title", "1 PUBL Held publ", "1 ABBR Held abbr", "1 NOTE Held source note",
        "0 @S2@ SOUR", "1 TITL Uncited source",
        "0 @N1@ SNOTE Shared note.",
        "0 @M1@ OBJE", "1 FILE https://example.org/a", "2 FORM text/html", "2 TITL Old title",
        "0 @M2@ OBJE", "1 FILE scans/a.jpg", "2 FORM image/jpeg", "1 TITL Held media title",
        "0 @R1@ REPO", "1 NAME Old archive",
        "0 @R2@ REPO", "1 NAME Spare archive",
        "0 @B1@ SUBM", "1 NAME A. Maker",
        "0 @B2@ SUBM", "1 NAME B. Maker",
        "0 TRLR",
    ];

    /// <summary>One verb on one structure: the changeset op, and the path its effect shows at.</summary>
    private sealed record Step(string Path, string Op)
    {
        public string People { get; init; } = "";
    }

    private sealed record Row(string Structure, Step? Create, Step? Update, Step? Delete);

    private static Step At(string path, string op) => new(path, op);

    private static string Vital(string record, string fact, string fields) =>
        $$"""{ "op": "createOrUpdateVital", "record": "{{record}}", "fact": "{{fact}}", {{fields}} }""";

    private static string Cite(string record, string address, string citation) =>
        $$"""{ "op": "createOrUpdateCitation", "record": "{{record}}", {{address}}, "citations": [ { "source": "@S1@", {{citation}} } ] }""";

    private static string Source(string xref, string fields) =>
        $$"""{ "op": "createOrUpdateSource", "xref": "{{xref}}", {{fields}} }""";

    private static string Note(string record, string fields) => $$"""{ "op": "createOrUpdateNote", "record": "{{record}}", {{fields}} }""";

    private static string Media(string fields) => $$"""{ "op": "createOrUpdateMedia", {{fields}} }""";

    private static string Path(params string[] tags) => string.Join(", ", tags.Select(t => $$"""{ "tag": "{{t}}" }"""));

    private static string Structure(string record, string path, string value) =>
        $$"""{ "op": "createOrUpdateStructure", "record": "{{record}}", "path": [ {{path}} ], "value": "{{value}}" }""";

    private static string Delete(string record, string path) => $$"""{ "op": "deleteStructure", "record": "{{record}}", "path": [ {{path}} ] }""";

    private const string BirthCitation = "\"fact\": \"BIRT\"";
    private const string NoteCitation = "\"note\": \"Old note.\"";
    private const string HeldMediaFile = "\"files\": [ { \"path\": \"scans/a.jpg\", \"mediaType\": \"image/jpeg\" } ]";

    private static readonly Row[] Rows =
    [
        new("fact",
            At("@I2@/BURI", Vital("@I2@", "BURI", "\"date\": \"1870\"")),
            At("@I1@/BIRT/DATE", Vital("@I1@", "BIRT", "\"date\": \"3 MAR 1795\"")),
            At("@I1@/OCCU", """{ "op": "deleteVital", "record": "@I1@", "fact": "OCCU" }""")),
        new("fact date",
            At("@I1@/OCCU/DATE", Vital("@I1@", "OCCU", "\"date\": \"1820\"")),
            At("@I1@/BIRT/DATE", Vital("@I1@", "BIRT", "\"date\": \"3 MAR 1795\"")),
            At("@I1@/BIRT/DATE", Vital("@I1@", "BIRT", "\"remove\": [\"date\"]"))),
        new("fact place",
            At("@I1@/OCCU/PLAC", Vital("@I1@", "OCCU", "\"place\": \"Salem\"")),
            At("@I1@/BIRT/PLAC", Vital("@I1@", "BIRT", "\"place\": \"Salem, Massachusetts\"")),
            At("@I1@/BIRT/PLAC", Vital("@I1@", "BIRT", "\"remove\": [\"place\"]"))),
        new("fact value",
            At("@I2@/OCCU", Vital("@I2@", "OCCU", "\"value\": \"miller\"")),
            At("@I1@/OCCU", Vital("@I1@", "OCCU", "\"value\": \"spinner\", \"match\": { \"value\": \"weaver\" }")),
            At("@I1@/OCCU", Vital("@I1@", "OCCU", "\"remove\": [\"value\"]"))),
        new("fact substructure",
            At("@I1@/BIRT/TYPE", Vital("@I1@", "BIRT", "\"date\": \"2 MAR 1795\", \"substructures\": [ { \"tag\": \"TYPE\", \"value\": \"home\" } ]")),
            At("@I1@/OCCU/TYPE", Vital("@I1@", "OCCU", "\"value\": \"weaver\", \"substructures\": [ { \"tag\": \"TYPE\", \"value\": \"trade\" } ]")),
            At("@I1@/OCCU/TYPE", Vital("@I1@", "OCCU", "\"value\": \"weaver\", \"substructures\": [ { \"tag\": \"TYPE\", \"value\": \"\" } ]"))),
        new("family fact",
            At("@F2@/MARR", Vital("@F2@", "MARR", "\"date\": \"1830\"")),
            At("@F1@/MARR/DATE", Vital("@F1@", "MARR", "\"date\": \"1816\"")),
            At("@F1@/MARR", """{ "op": "deleteVital", "record": "@F1@", "fact": "MARR" }""")),

        new("fact citation",
            At("@I2@/SEX/SOUR", Cite("@I2@", "\"fact\": \"SEX\"", "\"page\": \"p. 2\"")),
            At("@I1@/BIRT/SOUR/QUAY", Cite("@I1@", BirthCitation, "\"page\": \"p. 1\", \"quay\": 2")),
            At("@I1@/BIRT/SOUR", """{ "op": "deleteCitation", "record": "@I1@", "fact": "BIRT", "source": "@S1@" }""")),
        new("record citation",
            At("@F2@/SOUR", Cite("@F2@", "\"recordLevel\": true", "\"page\": \"p. 3\"")),
            At("@F1@/SOUR/PAGE", Cite("@F1@", "\"recordLevel\": true", "\"page\": \"p. 4\", \"replacesPage\": \"f. 1\"")),
            At("@F1@/SOUR", """{ "op": "deleteCitation", "record": "@F1@", "recordLevel": true, "source": "@S1@" }""")),
        new("note citation",
            At("@I1@/NAME/NOTE/SOUR", Cite("@I1@", "\"fact\": \"NAME\", \"note\": \"Name note.\"", "\"page\": \"p. 5\"")),
            At("@I1@/NOTE/SOUR/PAGE", Cite("@I1@", NoteCitation, "\"page\": \"n. 2\", \"replacesPage\": \"n. 1\"")),
            At("@I1@/NOTE/SOUR", """{ "op": "deleteCitation", "record": "@I1@", "note": "Old note.", "source": "@S1@" }""")),
        new("citation page",
            At("@I1@/OCCU/SOUR/PAGE", Cite("@I1@", "\"fact\": \"OCCU\"", "\"page\": \"p. 9\", \"replacesPage\": \"\"")),
            At("@I1@/BIRT/SOUR/PAGE", Cite("@I1@", BirthCitation, "\"page\": \"p. 8\", \"replacesPage\": \"p. 1\"")),
            At("@I1@/BIRT/SOUR/PAGE", Cite("@I1@", BirthCitation, "\"page\": \"p. 1\", \"remove\": [\"page\"]"))),
        new("citation grade",
            At("@I1@/NOTE/SOUR/QUAY", Cite("@I1@", NoteCitation, "\"page\": \"n. 1\", \"quay\": 3")),
            At("@I1@/BIRT/SOUR/QUAY", Cite("@I1@", BirthCitation, "\"page\": \"p. 1\", \"quay\": 2")),
            At("@I1@/BIRT/SOUR/QUAY", Cite("@I1@", BirthCitation, "\"page\": \"p. 1\", \"remove\": [\"quay\"]"))),
        new("citation commentary",
            At("@I1@/NOTE/SOUR/NOTE", Cite("@I1@", NoteCitation, "\"page\": \"n. 1\", \"commentary\": \"New comment.\"")),
            At("@I1@/BIRT/SOUR/NOTE", Cite("@I1@", BirthCitation, "\"page\": \"p. 1\", \"commentary\": \"Other comment.\"")),
            At("@I1@/BIRT/SOUR/NOTE", Cite("@I1@", BirthCitation, "\"page\": \"p. 1\", \"remove\": [\"commentary\"]"))),
        new("citation quoted text",
            At("@I1@/NOTE/SOUR/DATA/TEXT", Cite("@I1@", NoteCitation, "\"page\": \"n. 1\", \"dataText\": \"new text\"")),
            At("@I1@/BIRT/SOUR/DATA/TEXT", Cite("@I1@", BirthCitation, "\"page\": \"p. 1\", \"dataText\": \"other text\"")),
            At("@I1@/BIRT/SOUR/DATA/TEXT", """{ "op": "deleteCitationText", "record": "@I1@", "fact": "BIRT", "source": "@S1@", "page": "p. 1", "quay": 1, "text": "held text" }""")),
        new("citation web link",
            At("@I1@/BIRT/SOUR/OBJE", Cite("@I1@", BirthCitation, "\"page\": \"p. 1\", \"url\": \"https://example.org/b\"")),
            At("@I1@/NOTE/SOUR/OBJE", Cite("@I1@", NoteCitation, "\"page\": \"n. 1\", \"url\": \"https://example.org/c\"")),
            At("@I1@/NOTE/SOUR/OBJE", Cite("@I1@", NoteCitation, "\"page\": \"n. 1\", \"url\": \"\""))),
        new("web link title",
            At("@M00003@/FILE/TITL", Cite("@I1@", BirthCitation, "\"page\": \"p. 1\", \"url\": \"https://example.org/b\", \"urlTitle\": \"New\"")),
            At("@M1@/FILE/TITL", Cite("@I1@", NoteCitation, "\"page\": \"n. 1\", \"url\": \"https://example.org/a\", \"urlTitle\": \"Newer\"")),
            At("@M1@/FILE/TITL", Cite("@I1@", NoteCitation, "\"page\": \"n. 1\", \"url\": \"https://example.org/a\", \"urlTitle\": \"\""))),

        new("record note",
            At("@I2@/NOTE", Note("@I2@", "\"text\": \"A new note.\"")),
            At("@I1@/NOTE", Note("@I1@", "\"text\": \"A better note.\", \"note\": \"Old note.\"")),
            At("@I1@/NOTE", """{ "op": "deleteNote", "record": "@I1@", "note": "Old note." }""")),
        new("fact note",
            At("@I1@/BIRT/NOTE", Note("@I1@", "\"text\": \"Birth note.\", \"fact\": \"BIRT\"")),
            At("@I1@/NAME/NOTE", Note("@I1@", "\"text\": \"Better name note.\", \"note\": \"Name note.\", \"fact\": \"NAME\"")),
            At("@I1@/NAME/NOTE", """{ "op": "deleteNote", "record": "@I1@", "note": "Name note.", "fact": "NAME" }""")),
        new("note format",
            At("@I1@/NOTE/MIME", Note("@I1@", "\"text\": \"Old note.\", \"mime\": \"text/html\"")),
            At("@I1@/OCCU/NOTE/MIME", Note("@I1@", "\"text\": \"Trade note.\", \"mime\": \"text/html\", \"fact\": \"OCCU\"")),
            At("@I1@/NAME/NOTE/MIME", Note("@I1@", "\"text\": \"Name note.\", \"mime\": \"text/plain\", \"fact\": \"NAME\""))),
        new("shared note",
            At("@N00002@", """{ "op": "createOrUpdateStructure", "record": "@NewN@", "recordType": "SNOTE", "value": "Another shared note." }"""),
            At("@N1@", Note("@I1@", "\"text\": \"Shared, corrected.\", \"note\": \"Shared note.\"")),
            At("@I1@/SNOTE", """{ "op": "deleteNote", "record": "@I1@", "note": "Shared note." }""")),
        new("shared note citation",
            At("@N1@/SOUR", Structure("@N1@", Path("SOUR"), "@S1@")),
            At("@I1@/NOTE/SOUR", Structure("@I1@", Path("NOTE", "SOUR"), "@S2@")),
            At("@I1@/NOTE/SOUR", Delete("@I1@", Path("NOTE", "SOUR")))),

        new("source",
            At("@S00003@", Source("@NewS@", "\"title\": \"A new source\"")),
            At("@S2@/TITL", Source("@S2@", "\"title\": \"Renamed\"")),
            At("@S2@", """{ "op": "deleteSource", "xref": "@S2@" }""")),
        new("source author",
            At("@S2@/AUTH", Source("@S2@", "\"auth\": \"B. Author\"")),
            At("@S1@/AUTH", Source("@S1@", "\"auth\": \"C. Author\", \"allCitations\": true")),
            At("@S1@/AUTH", Source("@S1@", "\"auth\": \"\", \"allCitations\": true"))),
        new("source title",
            At("@S00003@/TITL", Source("@NewS@", "\"title\": \"A new source\"")),
            At("@S1@/TITL", Source("@S1@", "\"title\": \"Better title\", \"allCitations\": true")),
            At("@S1@/TITL", Delete("@S1@", Path("TITL")))),
        new("source publication",
            At("@S2@/PUBL", Source("@S2@", "\"publ\": \"Boston, 1890\"")),
            At("@S1@/PUBL", Source("@S1@", "\"publ\": \"Boston, 1891\", \"allCitations\": true")),
            At("@S1@/PUBL", Source("@S1@", "\"publ\": \"\", \"allCitations\": true"))),
        new("source short form",
            At("@S2@/ABBR", Source("@S2@", "\"abbr\": \"Short\"")),
            At("@S1@/ABBR", Source("@S1@", "\"abbr\": \"Shorter\", \"allCitations\": true")),
            At("@S1@/ABBR", Source("@S1@", "\"abbr\": \"\", \"allCitations\": true"))),
        new("source note",
            At("@S2@/NOTE", Source("@S2@", "\"note\": \"Read at the county office.\"")),
            At("@S1@/NOTE", Source("@S1@", "\"note\": \"Reworded.\", \"allCitations\": true")),
            At("@S1@/NOTE", Source("@S1@", "\"note\": \"\", \"allCitations\": true"))),

        new("media object",
            At("@M00003@", Media("\"xref\": \"@NewM@\", \"files\": [ { \"path\": \"scans/b.jpg\", \"mediaType\": \"image/jpeg\" } ]")),
            At("@M2@/TITL", Media($"\"xref\": \"@M2@\", \"title\": \"Renamed\", {HeldMediaFile}")),
            At("@M2@", """{ "op": "deleteMedia", "xref": "@M2@" }""")),
        new("media link",
            At("@I2@/OBJE", Media($"\"xref\": \"@M2@\", {HeldMediaFile}, \"attachTo\": [ {{ \"person\": \"@I2@\" }} ]")),
            At("@I1@/OBJE/TITL", Structure("@I1@", Path("OBJE", "TITL"), "Cover")),
            At("@I1@/OBJE", """{ "op": "deleteMediaLink", "xref": "@M2@", "person": "@I1@" }""")),

        new("partner link",
            At("@F2@/HUSB", """{ "op": "createOrUpdateSpouse", "person": "@I1@", "spouse": "@I2@", "family": "@F2@" }"""),
            At("@F1@/HUSB/PHRASE", Structure("@F1@", Path("HUSB", "PHRASE"), "the miller")),
            At("@F1@/HUSB", """
                { "op": "deleteChild", "family": "@F1@", "child": "@I4@" },
                { "op": "deleteSpouse", "person": "@I1@", "spouse": "@I3@" }
                """)),
        new("child link",
            At("@F2@/CHIL", """
                { "op": "createOrUpdateSpouse", "person": "@I1@", "spouse": "@I3@", "family": "@F2@" },
                { "op": "createOrUpdateChild", "family": "@F2@", "child": "@I2@" }
                """),
            At("@F1@/CHIL/PHRASE", Structure("@F1@", Path("CHIL", "PHRASE"), "a ward")),
            At("@F1@/CHIL", """{ "op": "deleteChild", "family": "@F1@", "child": "@I4@" }""")),
        new("family",
            At("@F00003@", """{ "op": "createOrUpdateChild", "family": "@NewF@", "child": "@I2@", "husb": "@I3@", "wife": "@I1@" }"""),
            At("@F1@/NOTE", Structure("@F1@", Path("NOTE"), "Corrected family note.")),
            At("@F1@", """{ "op": "deleteFamily", "family": "@F1@" }""")),
        new("person",
            At("@I00005@", """{ "op": "createOrUpdateChild", "family": "@F1@", "child": "@NewI@" }""") with { People = """{ "xref": "@NewI@", "name": "Lydia /Cole/" }""" },
            At("@I1@/NAME/GIVN", Structure("@I1@", Path("NAME", "GIVN"), "Mary")),
            At("@I4@", """{ "op": "deletePerson", "person": "@I4@" }""")),

        new("repository",
            At("@R00003@", """{ "op": "createOrUpdateStructure", "record": "@NewR@", "recordType": "REPO", "substructures": [ { "tag": "NAME", "value": "State archive" } ] }"""),
            At("@R1@/NAME", Structure("@R1@", Path("NAME"), "Town archive")),
            At("@R2@", """{ "op": "deleteStructure", "record": "@R2@" }""")),
        new("submitter",
            At("@U00001@", """{ "op": "createOrUpdateStructure", "record": "@NewU@", "recordType": "SUBM", "substructures": [ { "tag": "NAME", "value": "A. Reader" } ] }"""),
            At("@B1@/NAME", Structure("@B1@", Path("NAME"), "B. Writer")),
            At("@B2@", """{ "op": "deleteStructure", "record": "@B2@" }""")),
        new("header",
            At("@HEAD/COPR", Structure("HEAD", Path("COPR"), "Public domain")),
            At("@HEAD/DEST", Structure("HEAD", Path("DEST"), "Elsewhere")),
            At("@HEAD/DEST", Delete("HEAD", Path("DEST")))),
        new("association",
            At("@I2@/ASSO", """{ "op": "createOrUpdateStructure", "record": "@I2@", "path": [ { "tag": "ASSO" } ], "value": "@I3@", "substructures": [ { "tag": "ROLE", "value": "WITN" } ] }"""),
            At("@I1@/ASSO/ROLE", Structure("@I1@", Path("ASSO", "ROLE"), "NGHBR")),
            At("@I1@/ASSO", Delete("@I1@", Path("ASSO")))),
        new("alias",
            At("@I2@/ALIA", Structure("@I2@", Path("ALIA"), "@I3@")),
            At("@I1@/ALIA", Structure("@I1@", Path("ALIA"), "@I3@")),
            At("@I1@/ALIA", Delete("@I1@", Path("ALIA")))),
        new("family link details (pedigree, status)",
            At("@I4@/FAMC/STAT", Structure("@I4@", Path("FAMC", "STAT"), "PROVEN")),
            At("@I4@/FAMC/PEDI", Structure("@I4@", Path("FAMC", "PEDI"), "ADOPTED")),
            At("@I4@/FAMC/PEDI", Delete("@I4@", Path("FAMC", "PEDI")))),
        new("identifiers and restrictions (UID, EXID, REFN, RESN)",
            At("@I2@/REFN", Structure("@I2@", Path("REFN"), "A-12")),
            At("@I1@/RESN", Structure("@I1@", Path("RESN"), "LOCKED")),
            At("@I1@/RESN", Delete("@I1@", Path("RESN")))),
        new("extension structures",
            At("@I2@/_NICK", Structure("@I2@", Path("_NICK"), "Sonny")),
            At("@I1@/_NICK", Structure("@I1@", Path("_NICK"), "Merry")),
            At("@I1@/_NICK", Delete("@I1@", Path("_NICK")))),
    ];

    public static TheoryData<string, string> Covered()
    {
        var data = new TheoryData<string, string>();
        foreach (var (structure, verb, step) in Rows.SelectMany(Verbs))
            if (step is not null) data.Add(structure, verb);
        return data;
    }

    private static IEnumerable<(string Structure, string Verb, Step? Step)> Verbs(Row row) =>
    [
        (row.Structure, "create", row.Create),
        (row.Structure, "update", row.Update),
        (row.Structure, "delete", row.Delete),
    ];

    [Theory]
    [MemberData(nameof(Covered))]
    public void TheStructuresOp_DoesWhatItsVerbSays(string structure, string verb)
    {
        var step = Rows.SelectMany(Verbs).Single(v => v.Structure == structure && v.Verb == verb).Step!;
        WriteFile(Lines);
        string? before = Held(step.Path);

        var result = RunExpectSuccess($$"""{ "items": [ { "item": 1, "people": [ {{step.People}} ], "ops": [ {{step.Op}} ] } ] }""");

        string? after = Held(step.Path);
        if (verb == "create") Assert.True(before is null && after is not null, $"{step.Path}: '{before}' then '{after}' {string.Join("; ", result.Log)} {string.Join(" ", result.MintedXrefs)}");
        if (verb == "update") Assert.True(before is not null && after is not null && after != before, $"{step.Path}: '{before}' then '{after}'");
        if (verb == "delete") Assert.True(before is not null && (after is null || after.Length == 0), $"{step.Path}: '{before}' then '{after}'");
    }

    [Fact]
    public void EveryStructure_HasAnOpForEveryVerb() =>
        Assert.Empty(Rows.SelectMany(Verbs).Where(v => v.Step is null).Select(v => $"{v.Structure}: {v.Verb}"));

    // The text of the first structure at the path, or for a record or pointer list, its whole subtree.
    private string? Held(string path)
    {
        var steps = path.Split('/');
        var doc = ReadDoc();
        var node = steps[0] == "@HEAD" ? doc.Records[0] : doc.ByXref.GetValueOrDefault(steps[0]);
        foreach (string tag in steps.Skip(1)) node = node?.FirstChild(tag);
        if (node is null) return null;
        var siblings = node.Parent?.ChildrenByTag(node.Tag) ?? [node];
        return string.Join("|", siblings.Take(node.Tag == "FAMS" ? int.MaxValue : 1).Select(s => s.FullValue()));
    }
}
