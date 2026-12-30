using System.Text.Json;
using GedCore.Contract;

namespace GedFire.Mcp;

/// <summary>One field of a changeset object, as reported by describe_changeset_ops.</summary>
public sealed record ChangesetOpField(string Name, string Type, bool Required, string Description);

/// <summary>One changeset op kind's shape: its fields and one worked example.</summary>
public sealed record ChangesetOpDescriptor(
    string Op, string Verb, string Noun, string Summary,
    IReadOnlyList<ChangesetOpField> Fields, JsonElement Example);

/// <summary>One structure an op or the envelope holds (a citation, a people entry…), with its fields.</summary>
public sealed record ChangesetStructure(string Name, string Description, IReadOnlyList<ChangesetOpField> Fields);

/// <summary>The changeset file's own envelope (proposal/newSources/items/findings), independent of any op.</summary>
public sealed record ChangesetEnvelope(string Description, JsonElement Example);

public sealed record DescribeChangesetOpsResult(
    ChangesetEnvelope Envelope, IReadOnlyList<ChangesetStructure> Structures, IReadOnlyList<ChangesetOpDescriptor> Ops);

// ---------------------------------------------------------------------------
// Reference data for describe_changeset_ops: the readable guide to the
// changeset contract. Every field, type and requirement is read from
// ChangesetDialect, the table the contract checker and the published
// changeset schema are built from, so the guide cannot drift from either;
// only each op's summary and worked example are written here.
// ---------------------------------------------------------------------------

public static class ChangesetOpsCatalog
{
    static JsonElement Ex(string json) => JsonDocument.Parse(json).RootElement.Clone();

    public static readonly ChangesetEnvelope Envelope = new(
        "The whole changeset file's shape, independent of any one op (structure \"changeset\"). Every object " +
        "takes only the fields listed for it. \"proposal\" is an optional free-text label. \"newSources\" groups are " +
        "optional: each names the xref its ops define; a group is applied unconditionally unless some item in the " +
        "changeset cites its xref, in which case it applies only when a selected item (per the \"items\" argument) " +
        "cites it -- so excluding an item also excludes a source only that item needed. \"items\" is the numbered list " +
        "validate_changeset/apply_changeset's own \"items\" argument selects from (\"all\", or e.g. \"1,3\"); item " +
        "numbers need not be contiguous or sorted, and \"target\" is a free-text label for a human reviewer, not read " +
        "by either tool. An item's \"people\" declares, once, each new person its ops create; a spouse, child or parent " +
        "field names a person only by xref. A new record of any kind is named by a placeholder, @New<token>@ with any " +
        "letters, digits or underscores for the token (@NewI1@, @NewF1@ and @NewSource1@ below are only readable habits): " +
        "where the placeholder is first used fixes what kind of record it is, and apply mints the real xref. " +
        "\"citations\" is always an array and cites the fact or note the op writes; " +
        "a relationship op cites the family record in \"familyCitations\". A fact takes \"value\" (a string) or " +
        "\"date\" and \"place\" as its tag fixes: NAME and SEX take value, an event such as BIRT takes date and place, " +
        "        an attribute such as OCCU or RESI takes all three. Redraft a changeset written before the contract from its " +
                "finding with draft_changeset.",
        Ex($$"""
            {
              "proposal": "mercy-whitfield-death-record",
              "newSources": [
                { "xref": "@NewSource1@", "ops": [
                  { "op": "createOrUpdateSource", "xref": "@NewSource1@",
                    "title": "Death certificate, Mercy (Whitfield) Ash, 1870",
                    "auth": "New Hampshire Bureau of Vital Records" } ] }
              ],
              "items": [
                { "item": 1, "target": "@I2@ Mercy Whitfield -> cite her death and add her husband",
                  "people": [ { "xref": "@NewI1@", "name": "Nathaniel /Ash/", "sex": "M" } ],
                  "ops": [
                    { "op": "createOrUpdateVital", "record": "@I2@", "fact": "DEAT",
                      "date": "19 JAN 1870", "place": "Salisbury, New Hampshire",
                      "citations": [ { "source": "@NewSource1@", "page": "cert. 1870-0114",
                                       "dataText": "Mercy Ash, widow of Nathaniel, died 19 Jan 1870, aged 75",
                                       "quay": 2 } ] },
                    { "op": "createOrUpdateSpouse", "person": "@I2@", "spouse": "@NewI1@", "family": "@NewF1@",
                      "familyCitations": [ { "source": "@NewSource1@", "page": "cert. 1870-0114", "quay": 2 } ] } ] }
              ]
            }
            """));

    /// <summary>The structures the named ops hold, directly or through one another.</summary>
    public static IReadOnlyList<ChangesetStructure> StructuresOf(IReadOnlyCollection<string> ops)
    {
        var reached = new HashSet<string>(StringComparer.Ordinal);
        var next = new Queue<DialectShape>(ChangesetDialect.Ops.Where(o => ops.Contains(o.Name)));
        while (next.TryDequeue(out var shape))
            foreach (var name in shape.Fields.Select(f => f.Shape).OfType<string>())
                if (ChangesetDialect.Structures.FirstOrDefault(s => s.Name == name) is { } held && reached.Add(name))
                    next.Enqueue(held);
        return [.. Structures.Where(s => reached.Contains(s.Name))];
    }

    sealed record OpGuide(string Op, string Verb, string Noun, string Summary, string Example);

    static readonly OpGuide[] Guides =
    [
        new("createOrUpdateVital", "createOrUpdate", "Vital",
            "Assert a fact on a person or family: an event (BIRT, DEAT, MARR, CENS, BURI, …) by date and place, a text " +
            "fact (NAME, SEX) by value, or an attribute (OCCU, RESI, EVEN, …) by value, date and place. Absent → create; " +
            "identical → no-op; different → replaced unconditionally, old value logged. A repeatable tag (anything but " +
            "BIRT/DEAT/CHR/BAPM/BURI/CREM/SEX/NAME/MARR/DIV) refuses to overwrite an existing instance without \"match\" or " +
            "\"mode\":\"add\". A proven never-married answer is fact NMR with value \"0\" and its citations: pages print it, select_targets " +
            "withholds the person's New spouse card, and the points preview closes that card. A family event (" + string.Join("/", GedCore.FamilyEvents.Tags.Order(StringComparer.Ordinal)) +
            ") is refused on a person; record it on the couple's family. On an existing fact, \"substructures\" replace the held values of " +
            "each tag they name, and an empty value removes that tag. \"remove\" takes value, date or place off a held " +
            "fact and keeps the rest. draft_changeset writes only these tags: " + string.Join(", ", GedCore.Apply.CreateOrUpdateVitalOp.Facts) + ".",
            """
            { "op": "createOrUpdateVital", "record": "@I2@", "fact": "DEAT",
              "date": "19 JAN 1870", "place": "Salisbury, New Hampshire",
              "citations": [ { "source": "@S1@", "page": "cert. 1870-0114", "quay": 2 } ] }
            """),
        new("deleteVital", "delete", "Vital",
            "Remove a person's or family's fact or attribute subtree. Absent → no-op.",
            """{ "op": "deleteVital", "record": "@I2@", "fact": "CENS", "match": { "date": "1850" } }"""),
        new("createOrUpdateSpouse", "createOrUpdate", "Spouse",
            "Ensure a family links two people as partners, with an optional marriage fact. The spouse is an existing " +
            "person, or a new one declared in the item's people. \"family\" names an existing family to update, or a new " +
            "\"@New<token>@\" placeholder (for example \"@NewF1@\") to create one; omit it only when the two people already share exactly one family. " +
            "\"familyCitations\" cites the family record; the marriage's own citations sit inside \"marriage\".",
            """
            { "op": "createOrUpdateSpouse", "person": "@I1@", "spouse": "@I3@", "family": "@NewF1@",
              "marriage": { "date": "12 JUN 1865", "place": "Portland, Maine",
                            "citations": [ { "source": "@S3@", "quay": 3 } ] } }
            """),
        new("createOrUpdateChild", "createOrUpdate", "Child",
            "Ensure a person is a CHIL of a family. \"family\" is mandatory: an existing FAM is updated, or an unused xref " +
            "creates one, seeded by \"husb\"/\"wife\" (creation-only; use createOrUpdateSpouse to change partners on an " +
            "existing family). \"familyCitations\" cites the family record.",
            """{ "op": "createOrUpdateChild", "family": "@F1@", "child": "@I7@" }"""),
        new("createOrUpdateParent", "createOrUpdate", "Parent",
            "Ensure a person's parent family has the given parent in the given role. With one existing FAMC the target " +
            "family is implicit; with several, \"family\" is required. \"familyCitations\" cites the family record.",
            """{ "op": "createOrUpdateParent", "person": "@I7@", "role": "father", "parent": "@I1@" }"""),
        new("createOrUpdatePerson", "createOrUpdate", "Person",
            "Add the first person of a tree that holds no one, such as the empty tree `gedfire mcp` writes for a missing file: " +
            "name a @New<token>@ placeholder declared in the item's people, then write their facts as createOrUpdateVital ops on " +
            "the placeholder. A new person is refused once the tree holds anyone: every later person joins the tree through a " +
            "spouse, child or parent op. An existing person, as in this example, is a no-op.",
            """{ "op": "createOrUpdatePerson", "person": "@I1@" }"""),
        new("createOrUpdateSource", "createOrUpdate", "Source",
            "Create or update a SOUR record. Creating one needs a new \"@New<token>@\" xref and \"title\"; a source with the " +
            "same title, author and publ is reused. An update touches only the fields supplied. On a source several structures " +
            "cite, it goes to a copy cited by the facts this item cites it on, which must be at least one; allCitations instead " +
            "writes auth, publ or abbr on the source itself.",
            """
            { "op": "createOrUpdateSource", "xref": "@NewSource1@",
              "title": "Death certificate, Mercy (Whitfield) Ash, 1870",
              "auth": "New Hampshire Bureau of Vital Records" }
            """),
        new("deleteSource", "delete", "Source",
            "Remove a SOUR record. Refuses if any structure still cites it (remove those citations first, so provenance is never lost). Absent → no-op.",
            """{ "op": "deleteSource", "xref": "@S9@" }"""),
        new("createOrUpdateCitation", "createOrUpdate", "Citation",
            "Attach one or more source citations to a fact that already exists (a citation cannot create its fact — use " +
            "createOrUpdateVital for that). State each citation as it should read; nothing is removed or re-added by hand. " +
            "One source may be cited on many pages of the same fact, each page its own citation, and on one page at several " +
            "grades, each grade its own citation: an entry whose page and grade the fact already cites from that source " +
            "updates that citation, whatever text it quotes (text the entry omits is left alone); failing that, an entry whose " +
            "page the fact cites updates that citation, its grade among its fields; an entry on any other page is added beside the " +
            "others. A page is never changed unless the entry names the page it corrects in \"replacesPage\" (an error when " +
            "the fact cites no such page of the source; a finding asks for it with a citeOnly fact's \"replacesPage\", or a " +
            "draft_changeset note cite's, the corrected page being its source.locator, and repeating the correction is a no-op). Name a \"fact\", a \"note\" " +
            "or \"recordLevel\": \"note\" (its exact text) addresses the citations under one of the record's notes, or " +
            "with \"fact\" under a note of that fact, and \"recordLevel\": true addresses the " +
            "person or family record's own citations (on a family, the relationship provenance written by " +
            "createOrUpdateSpouse/Child/Parent). A citation may carry \"commentary\": a sentence or two of the author's " +
            "own comment, written as the citation's NOTE and printed after the source in the footnote; a new commentary " +
            "replaces the old. Source \"@VOID@\" with only \"commentary\" is the author's comment citing no source: it never " +
            "counts as evidence, so it never satisfies a required citation, and stating the same text again is a no-op.",
            """
            { "op": "createOrUpdateCitation", "record": "@I2@", "fact": "BIRT",
              "citations": [ { "source": "@S1@", "page": "p. 12", "quay": 3, "commentary": "The clerk wrote the year only." },
                             { "source": "@VOID@", "commentary": "His stone gives no year." } ] }
            """),
        new("deleteCitation", "delete", "Citation",
            "Remove one source's citation from a fact, from a note (named by its exact text via \"note\"), or — with " +
            "\"recordLevel\": true — from the person or family record's own citations; a note under a fact takes \"fact\" too. " +
            "When the structure cites the source on several pages, \"page\" says which; when it cites one page at several " +
            "grades, \"quay\" too. \"text\", the citation's DATA.TEXT exactly as held, selects the one citation of the source " +
            "that holds it, sought across every fact the selector matches; a text two selected citations hold is refused. " +
            "Source \"@VOID@\" with \"commentary\" " +
            "(its exact text) removes that commentary. Absent structure or absent citation → no-op.",
            """{ "op": "deleteCitation", "record": "@I2@", "fact": "BIRT", "source": "@S1@" }"""),
        new("deleteCitationText", "delete", "CitationText",
            "Remove the quoted text (DATA.TEXT) of one held citation and change nothing else: its source, page, grade and " +
            "commentary stay. The citation is selected by its structure (\"fact\" with \"match\", \"note\", or \"recordLevel\", " +
            "exactly as for deleteCitation), its \"source\", \"page\" and \"quay\" (each omitted for a citation that has none) " +
            "and its current \"text\", exactly as held. Refused, unlike the other deletes, when the selector matches no " +
            "citation or several, or the held text differs; so it is not repeatable. Logged as \"TEXT removed (<n> chars)\". " +
            "It writes no fact and closes no card. A changeset made only of these ops is reported strip-only " +
            "(stripOnly, strippedCitations, strippedCharacters); the strip_finding_quotations tool drafts one. When no value, " +
            "date and place single out the fact, the citation is sought across every fact \"match\" selects.",
            """
            { "op": "deleteCitationText", "record": "@I2@", "fact": "BIRT", "source": "@S1@", "page": "p. 12", "quay": 3,
              "text": "Mercy, d. of Aaron Whitfield, b. 2 Mar 1795" }
            """),
        new("deleteCitationPagePart", "delete", "CitationPagePart",
            "Remove one part of one held citation's page and change nothing else: its source, grade, quoted text and " +
            "commentary stay. The citation is selected as deleteCitationText selects one, by its structure, \"source\", " +
            "\"page\" (its current page, exactly as held) and \"quay\"; \"part\" is the text removed, its separator included. " +
            "Refused when the selector matches no citation or several, when the part is not in the page exactly once, or " +
            "when the page would be left blank. Under a policy file, the part must hold a banned phrase or pattern and the " +
            "page left must hold none. A changeset made only of these ops is reported page-only (pageOnly, pagesChanged); " +
            "the strip_page_paths tool drafts one.",
            """
            { "op": "deleteCitationPagePart", "record": "@I2@", "fact": "BIRT", "source": "@S1@", "page": "p. 12; cache C:/scans/p12.png",
              "quay": 3, "part": "; cache C:/scans/p12.png" }
            """),
        new("createOrUpdateNote", "createOrUpdate", "Note",
            "Attach research reasoning or conflict analysis to a record (never a dated fact assertion — use " +
            "createOrUpdateVital for those). \"fact\" writes a note under that fact, such as NAME. A shared note held in several " +
            "places changes only with \"allRecords\": true. A note with the exact requested text → no-op; \"note\" naming an existing " +
            "note's exact text rewrites it in place (its citations are kept unless \"replacedCitations\" is \"drop\"); otherwise a new note is created " +
            "after the record's other notes, or directly after the note whose exact text \"after\" gives. With \"deleteUncitedSources\" a source " +
            "whose dropped citation was its last in the file, once every op has applied, is deleted too. With \"purpose\": \"biography\" the note is a " +
            "person's cited biographical prose (service, occupation, migration, probate…), written as a plain note with its " +
            "citations: a citation it gains that none of the person's cited notes carried before (same source and page), or " +
            "text that matches none of the person's notes (case, whitespace and punctuation folded), " +
            "earns biography credit. Citations render the note as a cited narrative paragraph.",
            """
            { "op": "createOrUpdateNote", "record": "@I4@",
              "text": "The barque Corinth was lost with all hands in August 1842; Pratt (p. 131) is the only account naming Levi among the crew." }
            """),
        new("deleteNote", "delete", "Note",
            "Remove a note, keyed by its exact current text (\"note\"), with its citations. Absent → no-op. With " +
            "\"deleteUncitedSources\" a source those citations named is deleted too, when nothing in the file cites it once every op has applied. " +
            "\"fact\" names the tag of the fact that holds the note, such as \"NAME\" for a note on a person's name, which the family page " +
            "prints as a biography paragraph; two notes with the text under the record's facts of that tag are refused. A note the record " +
            "holds as a pointer to a shared note loses the pointer, and the shared note itself is deleted once nothing in the file points to it.",
            """{ "op": "deleteNote", "record": "@I4@", "note": "Superseded by the 1870 death certificate." }"""),
        new("createOrUpdateMedia", "createOrUpdate", "Media",
            "Create or update an OBJE record (one or more files) and optionally attach it to people/families. Keyed by " +
            "\"xref\" when given, otherwise by the exact set of \"files\" paths. On the family page an image file whose " +
            "\"medium\" is \"_PORTRAIT\" is its person's portrait, small on their card; every other media object prints " +
            "in the biography section (a landscape image at its full width, a tall one narrower and centered), with its person's biography or, for a family's, after the couple's.",
            """
            { "op": "createOrUpdateMedia",
              "files": [ { "path": "photos/mercy-ash.jpg", "mediaType": "image/jpeg", "medium": "_PORTRAIT", "title": "Portrait, c. 1855" } ],
              "attachTo": [ { "person": "@I2@" } ] }
            """),
        new("deleteMedia", "delete", "Media",
            "Remove an OBJE record and every link to it across the file. Absent → no-op.",
            """{ "op": "deleteMedia", "xref": "@M3@" }"""),
        new("deleteMediaLink", "delete", "MediaLink",
            "Unlink a media object from one person or family (give \"person\" or \"family\"), leaving the OBJE record " +
            "and its other links in the file. Not linked → no-op. Use deleteMedia to remove the object itself.",
            """{ "op": "deleteMediaLink", "xref": "@M3@", "person": "@I2@" }"""),
        new("deleteSpouse", "delete", "Spouse",
            "Remove one partner's link (and back-link) from the family the two people share. A family left with no " +
            "partners or children is deleted. No shared family, or not a partner → no-op.",
            """{ "op": "deleteSpouse", "person": "@I1@", "spouse": "@I2@" }"""),
        new("deleteChild", "delete", "Child",
            "Remove a CHIL link (and the child's back-link). A family left with no partners or children is deleted. Absent → no-op.",
            """{ "op": "deleteChild", "family": "@F1@", "child": "@I7@" }"""),
        new("deleteParent", "delete", "Parent",
            "Remove the father/mother link (and back-link) from a person's parent family; \"parent\" names who must hold the role. Absent → no-op.",
            """{ "op": "deleteParent", "person": "@I7@", "role": "father", "parent": "@I1@" }"""),
        new("deletePerson", "delete", "Person",
            "Remove a person's INDI record, with its facts, notes and citations, and every link to it (partner and child " +
            "links, ASSO). A family left with no partners or children is deleted. Absent → no-op. To fold a duplicate into " +
            "another person instead, use mergePerson.",
            """{ "op": "deletePerson", "person": "@I9@" }"""),
        new("createOrUpdateStructure", "createOrUpdate", "Structure",
            "Write any standard or extension structure the other ops do not: repositories, the submitter, the header, shared " +
            "notes, associations, aliases, pedigree, identifiers and restrictions. Checked against GEDCOM 7: where the tag may " +
            "stand, how many, and what value it takes. Family links, media files and CHAN are refused.",
            """
            { "op": "createOrUpdateStructure", "record": "@NewR@", "recordType": "REPO",
              "substructures": [ { "tag": "NAME", "value": "County archive" } ] }
            """),
        new("deleteStructure", "delete", "Structure",
            "Remove any structure, or a REPO, SUBM, SNOTE or extension record that nothing points to. A structure GEDCOM 7 " +
            "requires cannot be removed alone. Absent → no-op.",
            """{ "op": "deleteStructure", "record": "@I1@", "path": [ { "tag": "ASSO", "value": "@I2@" } ] }"""),
        new("deleteFamily", "delete", "Family",
            "Remove a FAM record, with its facts, notes and citations, and every link to it. The partners and children " +
            "stay in the file. Absent → no-op. To unlink one member, use deleteSpouse, deleteChild or deleteParent.",
            """{ "op": "deleteFamily", "family": "@F4@" }"""),
        new("mergePerson", "merge", "Person",
            "Fold a duplicate INDI into a survivor. Facts present on only one side are unioned onto the survivor " +
            "automatically; a fact tag present on both sides with a differing value is a conflict that must be resolved " +
            "explicitly via \"facts\" (this op never guesses which side is correct). Every FAMS/FAMC the duplicate held, " +
            "and every pointer elsewhere in the file naming it, is redirected to the survivor; the duplicate record is then " +
            "deleted. A note is left only when \"survivorNote\" gives one. A conflicting fact resolved by \"facts\" discards the side not kept with its citations; " +
            "the ones to keep go in that resolution's \"citations\".",
            """
            { "op": "mergePerson", "survivor": "@I2@", "duplicate": "@I9@",
              "facts": [ { "fact": "BIRT", "keep": "value", "date": "24 SEP 1930", "place": "Salisbury, New Hampshire" } ] }
            """),
        new("mergeFamily", "merge", "Family",
            "Fold a second FAM record of one couple into a survivor. Partners, children, citations, notes and media are " +
            "unioned, and a fact both state alike keeps the citations of both. A fact they state differently must be " +
            "resolved in \"facts\". Refused when the partners differ: merge those people first. Every pointer to the " +
            "duplicate moves to the survivor and the duplicate is deleted. A note is left only when \"survivorNote\" gives one.",
            """{ "op": "mergeFamily", "survivor": "@F2@", "duplicate": "@F9@" }"""),
    ];

    public static readonly IReadOnlyList<ChangesetOpDescriptor> Ops =
        [.. Guides.Select(g => new ChangesetOpDescriptor(
            g.Op, g.Verb, g.Noun, g.Summary, FieldsOf(ChangesetDialect.FindOp(g.Op)!), Ex(g.Example)))];

    public static readonly IReadOnlyList<ChangesetStructure> Structures =
        [.. ChangesetDialect.Structures.Select(s => new ChangesetStructure(s.Name, s.Description, FieldsOf(s)))];

    // The op field names the op itself; every other field is listed as the dialect defines it.
    static IReadOnlyList<ChangesetOpField> FieldsOf(DialectShape shape) =>
        [.. shape.Fields.Where(f => f.Name != ChangesetDialect.Op)
            .Select(f => new ChangesetOpField(f.Name, TypeOf(f), f.Required, f.Description))];

    static string TypeOf(DialectField field)
    {
        string type = field.Type switch
        {
            DialectType.String => "string",
            DialectType.Integer => "integer",
            DialectType.Boolean => "boolean",
            DialectType.StringArray => "array of string",
            DialectType.StringOrObjectArray => $"array of string or {field.Shape}",
            DialectType.Object => $"object ({field.Shape})",
            _ => field.Shape == ChangesetDialect.Op ? "array of op" : $"array of {field.Shape}",
        };
        return field.Values.Count > 1 ? $"{type}: {string.Join(" | ", field.Values.Select(v => $"\"{v}\""))}" : type;
    }
}
