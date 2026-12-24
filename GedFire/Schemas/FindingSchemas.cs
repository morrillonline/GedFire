using System.Text.Json.Nodes;

namespace GedFire.Schemas;

// ---------------------------------------------------------------------------
// The JSON Schema fragments of the finding-file contract, shared by the tool
// input schemas that accept them (draft_changeset's findings, match_record's
// record) and the standalone documents SchemaCatalog publishes, so the two
// cannot drift apart.
// ---------------------------------------------------------------------------

public static class FindingSchemas
{
    /// <summary>The identity argument a finding carries.</summary>
    public const string ArgumentJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "description": "The identity argument correlation wrote for this finding: why this person and not a same-named rival. Carried unchanged into the changeset's findings table for draft_package to present; never applied. GedFire checks these rules and not the reasoning: (1) anchors lists at least one anchor; (2) identity is a non-empty survey; (3) each exclusion names its rival by xref and carries a contradiction or a fact, and against a document the xref is a person whose tree holds exactly the contradiction's tree value; (4) when every anchor is an object of class A4 (name, place and date alone), the draft adds no relation, no new person and no fact on a family; (5) difficulty is low, medium or high.",
          "properties": {
            "anchors": {
              "type": "array",
              "minItems": 1,
              "description": "Why him: the anchoring facts, one each. A string, as before 4.5, has no class; an object names its class, and match_record's candidates[].anchors can be copied unchanged.",
              "items": {
                "anyOf": [
                  { "type": "string" },
                  {
                    "type": "object",
                    "additionalProperties": false,
                    "properties": {
                      "class": { "type": "string", "enum": ["A1", "A2", "A3", "A4"], "description": "A1 a stated relationship to a matched person; A2 the household maps onto a known family; A3 a spouse's name matches, with one party known; A4 name, place and compatible date only." },
                      "text": { "type": "string", "minLength": 1, "pattern": "^[^\\r\\n]*\\S[^\\r\\n]*$", "description": "The anchor, one line." },
                      "finding": { "type": "string", "description": "The finding whose record states the anchor, when it is not this finding." }
                    },
                    "required": ["class", "text"]
                  }
                ]
              }
            },
            "identity": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "The sentence the author wrote saying how the identity was resolved, e.g. the find_person or match_record survey; presented as written." },
            "exclusions": {
              "type": "array",
              "description": "Why not others: one entry per excluded rival.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "xref": { "type": "string", "pattern": "^@[^@]+@$", "description": "The excluded rival." },
                  "name": { "type": "string" },
                  "contradiction": {
                    "type": "object",
                    "additionalProperties": false,
                    "description": "The fact that excludes the rival, copied from match_record's contradictions unchanged. Against a document, tree must be what the tree holds for xref and field.",
                    "properties": {
                      "field": { "type": "string", "enum": ["sex", "birthYear", "deathYear", "eventYear", "birthPlace", "spouse", "parent", "recordPerson", "recordDeathYear", "aliveAfter", "minAge", "estimatedBirth"] },
                      "record": { "type": "string" },
                      "tree": { "type": "string" }
                    },
                    "required": ["field", "record", "tree"]
                  },
                  "fact": { "type": "string", "minLength": 1, "pattern": "^[^\\r\\n]*\\S[^\\r\\n]*$", "description": "The excluding fact in words." },
                  "finding": { "type": "string", "description": "The finding whose record shows the excluding fact." }
                },
                "required": ["xref"],
                "anyOf": [{ "required": ["contradiction"] }, { "required": ["fact"] }]
              }
            },
            "cautions": { "type": "string", "description": "Conflicts weighed; omit for none." },
            "difficulty": { "type": "string", "enum": ["low", "medium", "high"] }
          },
          "required": ["anchors", "identity"]
        }
        """;

    /// <summary>One draft_changeset findings entry; <see cref="FindingJson"/> adds its argument.</summary>
    const string FindingWithoutArgumentJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "id": { "type": "string", "description": "The finding's identifier, echoed in decisions." },
            "purpose": { "type": "string", "enum": ["biography", "dead-end"], "description": "How the finding will be used. biography: its record is cited by a biography note entry (draft_changeset notes or notesPath), not only drafted as facts, so it is valid with no facts or relations; it may still carry them. draft_changeset refuses it when no note entry of the draft cites it. dead-end: a search that found nothing, kept for the reviewer: it holds search and no facts, relations, people, existingPeople or argument, is never drafted, cited, correlated or scored, and draft_package lists it under deadEndPaths." },
            "search": {
              "type": "object",
              "additionalProperties": false,
              "description": "The search as it was run: on a dead end, the search that found nothing (required); on any other finding, the search that found its record (optional, hits at least 1). Carried unchanged into the changeset's findings table and shown by draft_package beside the finding's source; no GEDCOM line comes from it, and it does not change the finding's id.",
              "properties": {
                "query": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "The search as typed; for a record found by reading a film or a register page by page, the part examined, e.g. \"film 007712345, images 40-71, read page by page\"." },
                "filters": { "type": "array", "items": { "type": "string", "minLength": 1, "pattern": "\\S" }, "description": "Each filter as set, e.g. \"place:Larkspur, Fictional County\"; empty when none was." },
                "hits": { "type": "integer", "minimum": 0, "description": "The results the search returned." },
                "coverage": {
                  "type": "object",
                  "additionalProperties": false,
                  "properties": {
                    "place": { "type": "string", "minLength": 1, "pattern": "\\S" },
                    "from": { "type": "integer", "minimum": 1, "maximum": 9999, "description": "The first year searched." },
                    "to": { "type": "integer", "minimum": 1, "maximum": 9999, "description": "The last year searched, not before from." }
                  },
                  "required": ["place", "from", "to"]
                },
                "spellings": { "type": "array", "minItems": 1, "items": { "type": "string", "minLength": 1, "pattern": "\\S" }, "description": "Every spelling of the name searched." }
              },
              "required": ["query", "filters", "hits", "coverage", "spellings"]
            },
            "extract": { "type": "string", "description": "The verbatim extract of the record: the reviewer's evidence, kept in the changeset's findings table and read by check_plausibility. A drafted citation quotes none of it; it gives the source, page, grade and commentary." },
            "source": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "ref": { "type": "string", "pattern": "^@[^@]+@$", "description": "An existing source record's xref, cited instead of the source the name and author would find; use it when the document holds several sources with this title and author. name (and author, when given) must agree with the record's." },
                "name": { "type": "string", "description": "The collection, e.g. \"Find a Grave\"; one source record is made per name and author." },
                "author": { "type": "string" },
                "publication": { "type": "string", "minLength": 1, "description": "Place, publisher and year, written on a new source record only when every finding of the collection that gives them agrees. Keep them out of the locator." },
                "url": { "type": "string", "description": "Written on the source record only when every finding of the collection gives the same one." },
                "locator": { "type": "string", "minLength": 1, "description": "Copied verbatim into each citation's page; with replacesPage, the corrected page that replaces the held one. Omit it only to add to a held citation of this source that has no page: every fact then has citeOnly, and the fact it selects must already cite the source without a page." },
                "accessed": { "type": "string" },
                "class": { "type": "string", "enum": ["original", "image copy", "derivative", "authored", "user-contributed"] },
                "information": { "type": "string", "enum": ["primary", "secondary", "undetermined"] }
              },
              "required": ["name", "class", "information"]
            },
            "target": {
              "type": "object",
              "additionalProperties": false,
              "description": "The person the work is for; findings with the same xref and card become one item.",
              "properties": {
                "xref": { "type": "string", "pattern": "^@[^@]+@$" },
                "card": { "type": "string" },
                "name": { "type": "string", "description": "Checked against the name recorded for the xref." }
              },
              "required": ["xref"]
            },
            "facts": {
              "type": "array",
              "description": "The facts to assert, each graded on its own.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "record": { "type": "string", "pattern": "^@[^@]+@$", "description": "The person or family the fact belongs to." },
                  "fact": { "type": "string", "description": "The GEDCOM tag, e.g. BIRT, DEAT, BURI, MARR; describe_changeset_ops lists every tag createOrUpdateVital takes from a draft. A family event (MARR, DIV, ENGA, …) goes on the couple's family, never a person; on a person it may only be withdrawn." },
                  "date": { "type": "string", "description": "A GEDCOM 7 date, e.g. \"1 JUN 1840\", \"ABT 1840\", \"BET 1840 AND 1845\" or \"FROM 1840 TO 1845\"; case is ignored." },
                  "place": { "type": "string" },
                  "value": { "type": "string", "description": "The fact's text payload: a NAME change (\"Ralph /Morrill/\"), or an attribute's description such as OCCU \"husbandman\". NAME and SEX take no date or place; an attribute may also take them. An OCCU date names no day: a year, ABT, BEF, AFT or a range. An event such as MARR takes only \"Y\", and then no date or place: the record says it happened and nothing more (written as 1 MARR Y; a date or place the tree holds is cited instead)." },
                  "allowSurnameChange": { "type": "boolean", "description": "Explicit permission for this NAME value to change the existing person's surname; default false. Only applies to NAME assertions with a value." },
                  "quay": { "type": "integer", "minimum": 0, "maximum": 3 },
                  "class": { "type": "string", "enum": ["original", "image copy", "derivative", "authored", "user-contributed"], "description": "Overrides the source's class for this fact." },
                  "information": { "type": "string", "enum": ["primary", "secondary", "undetermined"], "description": "Overrides the source's information class for this fact." },
                  "excerpt": { "type": "string", "description": "The words of extract that support this fact, quoted word for word from it. One quoted text carries one grade, so a differently graded fact needs its own excerpt. It is not copied into the tree." },
                  "substructures": {
                    "type": "array",
                    "description": "Extra lines under the fact, e.g. [{\"tag\": \"TYPE\", \"value\": \"Pension Application\"}] on an EVEN. A fact with substructures is added, never matched by date.",
                    "items": {
                      "type": "object",
                      "additionalProperties": false,
                      "properties": { "tag": { "type": "string" }, "value": { "type": "string" } },
                      "required": ["tag", "value"]
                    }
                  },
                  "replacedCitations": { "type": "string", "enum": ["keep", "drop"], "description": "What becomes of the citations on a fact whose value this replaces. Default keep for a value that refines the old one; drop for a contradicted value replaced by evidence or replaceHeld, and for NAME, which refuses keep. A corrected value and its citations leave the record." },
                  "citeOnly": { "type": "boolean", "description": "Only add this finding's citation to a fact the record already holds. date and place then select the instance when the record has several." },
                  "replacesPage": { "type": "string", "minLength": 1, "description": "With citeOnly: the exact page of a held citation of this finding's source on the fact, which source.locator corrects (the page is rewritten; its grade, any quoted text and commentary stay unless this finding gives its own grade or commentary). Needs source.locator, which must differ from it; an error when the fact holds no such page. Not with commentaryOnly or withdraw." },
                  "replaceHeld": { "type": "string", "minLength": 1, "description": "The reason to write this value over the one the record holds, even a more specific or better-cited one (a single-valued fact). A contradicted value's citations are removed unless replacedCitations says otherwise." },
                  "withdraw": { "type": "string", "minLength": 1, "description": "The reason to delete the fact the record holds, with nothing in its place; date, place and value select the instance. Its citations are removed with it. The reason and this finding's evidence travel in the changeset's findings table for the reviewer; nothing about the removed value is written into a note." },
                  "cites": {
                    "type": "array",
                    "description": "Other findings whose records also support this fact, whatever their target or status: another finding drafted with this one, or one staged as <id>.json beside this file. The fact keeps its own finding's citation at quay and gains one citation per entry, carrying the cited finding's source and locator; nothing else is drafted from the cited finding. Not with withdraw.",
                    "items": {
                      "type": "object",
                      "additionalProperties": false,
                      "properties": {
                        "finding": { "type": "string", "minLength": 1, "description": "The id of the finding cited; not this fact's own finding." },
                        "quay": { "type": "integer", "minimum": 0, "maximum": 3, "description": "The grade of the cited record for this fact, at most its source's ceiling. One quoted text carries one grade, so a differently graded cite needs its own excerpt." },
                        "excerpt": { "type": "string", "description": "The words of the cited finding's extract that support this claim, quoted word for word from it. It is not copied into the tree." },
                        "commentary": { "type": "string", "minLength": 1, "pattern": "^[^\\r\\n]*$", "description": "A sentence or two on what this cited record shows for the fact, printed after its source in the fact's footnote. No record ids." }
                      },
                      "required": ["finding", "quay"]
                    }
                  },
                  "commentary": { "type": "string", "minLength": 1, "pattern": "^[^\\r\\n]*$", "description": "A sentence or two of the author's comment on this finding's evidence for the fact, such as why its reading is preferred over another record's, or that a date is derived from an age. Printed after the source in the fact's footnote; discussion of evidence belongs here, never in a note. No record ids. Not with withdraw." },
                  "commentaryOnly": { "type": "boolean", "description": "Add only commentary to the fact the record holds, as a comment citing no source (SOUR @VOID@); date and place select the instance. Nothing is asserted and this finding's source is not cited, so quay, value, excerpt, cites and the other claim fields do not apply." }
                },
                "required": ["record", "fact"],
                "if": { "properties": { "commentaryOnly": { "const": true } }, "required": ["commentaryOnly"] },
                "then": { "required": ["commentary"] },
                "else": { "required": ["quay"] }
              }
            },
            "existingPeople": {
              "type": "array",
              "description": "Existing people explicitly bound by xref, without creating a person or asserting a relationship. Targets and person references in relations also bind people; a facts[].record alone does not.",
              "items": { "type": "string", "pattern": "^@[^@]+@$" }
            },
            "people": {
              "type": "array",
              "description": "New people this finding adds, each named by a placeholder xref. A person is created by the relation that links them; give their facts under facts with the placeholder as record.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "xref": { "type": "string", "pattern": "^@New[A-Za-z0-9_]+@$", "description": "A placeholder such as @NewI1@; apply mints the real xref." },
                  "name": { "type": "string", "description": "GEDCOM form, e.g. \"Sarah /Blake/\"." },
                  "sex": { "type": "string", "enum": ["M", "F"], "description": "Required for a person a relation places as spouse, parent, husb or wife, so the role can be typed." }
                },
                "required": ["xref", "name"]
              }
            },
            "relations": {
              "type": "array",
              "description": "Links this finding establishes or, with the unlink kinds, removes, in the changeset dialect's terms. Each added link is cited on its family with the finding's source at its own quay, and with each finding it cites; a child relation with from moves an existing child between families. Family xrefs for new families are placeholders such as @NewF1@; facts about the family (MARR) use that xref as record.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "kind": { "type": "string", "enum": ["spouse", "child", "parent", "unlink-child", "unlink-parent"], "description": "unlink-child and unlink-parent remove an existing link; they take no quay, excerpt, cites or commentary, because a removal op carries no citation." },
                  "person": { "type": "string", "description": "spouse, parent and unlink-parent: the known person (the child, for parent and unlink-parent). An existing xref, or a person an earlier relation created." },
                  "spouse": { "type": "string", "description": "spouse: the partner, existing or declared in people." },
                  "child": { "type": "string", "description": "child and unlink-child: the child, existing or declared in people (an existing person for unlink-child, or for a child with from)." },
                  "parent": { "type": "string", "description": "parent: the parent, existing or declared in people." },
                  "role": { "type": "string", "enum": ["father", "mother"], "description": "parent and unlink-parent: which parent." },
                  "family": { "type": "string", "description": "The family: required for spouse, child and unlink-child (the family the child leaves), optional for parent and unlink-parent. A placeholder creates it, except for the removals." },
                  "from": { "type": "string", "description": "child: an existing family the child is moved out of, so the child ends up in family only. The child must be listed in it." },
                  "husb": { "type": "string", "description": "child: father, used only when this relation creates the family." },
                  "wife": { "type": "string", "description": "child: mother, used only when this relation creates the family." },
                  "notDuplicateOf": { "type": "array", "items": { "type": "string" }, "description": "spouse, child and parent: existing people already confirmed not to be the new person. A draft is refused when the person it attaches to already has a parent in the same role, or a spouse or child whose name agrees (the same surname and a given name in common, after abbreviations such as Wm are expanded); listing that relative here lets it through, for example to replace a parent knowingly." },
                  "excerpt": { "type": "string", "description": "The words of extract that support this relation, quoted word for word from it. One quoted text carries one grade, so a differently graded claim needs its own excerpt. It is not copied into the tree." },
                  "quay": { "type": "integer", "minimum": 0, "maximum": 3, "description": "Required except for unlink-child, unlink-parent and commentaryOnly." },
                  "cites": {
                    "type": "array",
                    "description": "spouse, child and parent: other findings whose records also support this link, whatever their target or status: another finding drafted with this one, or one staged as <id>.json beside this file. The link keeps its own finding's citation at quay and its family gains one citation per entry, carrying the cited finding's source and locator; nothing else is drafted from the cited finding.",
                    "items": {
                      "type": "object",
                      "additionalProperties": false,
                      "properties": {
                        "finding": { "type": "string", "minLength": 1, "description": "The id of the finding cited; not this relation's own finding." },
                        "quay": { "type": "integer", "minimum": 0, "maximum": 3, "description": "The grade of the cited record for this link, at most its source's ceiling. One quoted text carries one grade, so a differently graded cite needs its own excerpt." },
                        "excerpt": { "type": "string", "description": "The words of the cited finding's extract that support this claim, quoted word for word from it. It is not copied into the tree." },
                        "commentary": { "type": "string", "minLength": 1, "pattern": "^[^\\r\\n]*$", "description": "A sentence or two on what this cited record shows for the link, printed after its source in the family's footnote. No record ids." }
                      },
                      "required": ["finding", "quay"]
                    }
                  },
                  "commentary": { "type": "string", "minLength": 1, "pattern": "^[^\\r\\n]*$", "description": "spouse, child and parent: a sentence or two of the author's comment on this finding's evidence for the link, such as an index misreading a name the image shows, written on the family citation and printed after the source in its footnote. Commentary that several findings of one item give the same source and page on one family is joined. No record ids." },
                  "commentaryOnly": { "type": "boolean", "description": "spouse, child and parent: add only commentary to the family of a link the tree already holds, as a comment citing no source (SOUR @VOID@). Nothing is asserted and this finding's source is not cited, so quay, excerpt, cites, notDuplicateOf, from, husb, wife and replacesPage do not apply. Refused when the tree does not hold the link." },
                  "replacesPage": { "type": "string", "minLength": 1, "description": "spouse, child and parent: the exact page of a held citation of this finding's source on the family, which source.locator corrects (the page is rewritten; its grade, any quoted text and commentary stay unless this finding gives its own grade or commentary). Needs source.locator, which must differ from it; an error when the family holds no such page. Not with commentaryOnly, unlink-child or unlink-parent." }
                },
                "required": ["kind"],
                "if": { "properties": { "commentaryOnly": { "const": true } }, "required": ["commentaryOnly"] },
                "then": { "required": ["commentary"] }
              }
            }
          },
          "required": ["id", "extract", "source", "target"],
          "if": { "properties": { "purpose": { "const": "dead-end" } }, "required": ["purpose"] },
          "then": {
            "required": ["search"],
            "properties": { "source": { "required": ["locator", "accessed"], "not": { "anyOf": [{ "required": ["ref"] }, { "required": ["author"] }, { "required": ["publication"] }, { "required": ["url"] }] } }, "target": { "not": { "required": ["name"] } } },
            "not": { "anyOf": [{ "required": ["facts"] }, { "required": ["relations"] }, { "required": ["people"] }, { "required": ["existingPeople"] }, { "required": ["argument"] }] }
          },
          "else": { "properties": { "search": { "properties": { "hits": { "minimum": 1 } } } } }
        }
        """;

    /// <summary>One draft_changeset findings entry, including its argument.</summary>
    public static readonly string FindingJson = SchemaComposer.Compose(FindingWithoutArgumentJson, finding =>
        finding["properties"]!["argument"] = JsonNode.Parse(ArgumentJson));

    /// <summary>One draft_changeset notes entry: a biography note the author wrote, or the withdrawal of a held note.</summary>
    public const string NoteEntryJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "description": "One note of a person's biography, in the order written: the author's text, exactly as it is to stand, citing the findings that support it; or the withdrawal of a note the record holds. A note is usually one paragraph; a blank line in text starts another paragraph of the same note, and the note's footnotes print after its last paragraph. A held note is named by the start of its text (replace, after, match): enough of it to name exactly one note on the record, compared with runs of spaces and line breaks as one space.",
          "properties": {
            "record": { "type": "string", "pattern": "^@[^@]+@$", "description": "The person the note is on; for a withdrawal, the person or family holding the note." },
            "text": { "type": "string", "minLength": 1, "description": "The note's full text, as the author wrote it; never joined with another note. Refer to people and sources by name, not record id." },
            "cites": {
              "type": "array",
              "minItems": 1,
              "description": "The findings that support this note, each cited at its own grade: a finding of the draft, or one staged as <id>.json beside a finding file or the notes file. A cited finding lends only its source and locator; it is not drafted because it is cited.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "finding": { "type": "string", "minLength": 1, "description": "The id of the finding cited." },
                  "quay": { "type": "integer", "minimum": 0, "maximum": 3 },
                  "excerpt": { "type": "string", "description": "The words of the cited finding's extract that support this note, quoted word for word from it. It is not copied into the tree." },
                  "commentary": { "type": "string", "minLength": 1, "pattern": "^[^\\r\\n]*$", "description": "A sentence or two on what this cited record shows, printed after its source in the note's footnote. No record ids." },
                  "replacesPage": { "type": "string", "minLength": 1, "description": "The exact page of a held citation of the cited finding's source on this note, which that finding's source.locator corrects (the page is rewritten; its quoted text and commentary stay unless this cite gives its own commentary). text must be the held note's full text; not with replace. Needs the finding's source.locator, which must differ from it; an error when the note holds no such page." }
                },
                "required": ["finding", "quay"]
              }
            },
            "replace": { "type": "string", "minLength": 1, "description": "The start of a held note this one rewrites. The note keeps its place; its citations are dropped, and a source left cited nowhere is deleted; text and cites are given in full, as for a new note." },
            "after": { "type": "string", "minLength": 1, "description": "The start of the note this one then stands directly after: a held note, or one an earlier entry writes. Entries after the same note stand in the order given. Without it a new note goes after the person's other notes." },
            "withdraw": { "type": "string", "minLength": 1, "description": "The reason to delete the held note match names, with its citations and nothing in its place; a source left cited nowhere is deleted. Takes match and no text, cites, replace or after." },
            "match": { "type": "string", "minLength": 1, "description": "With withdraw: the start of the paragraph to delete, wherever the biography area prints it from: a held note, a shared note the record points to, a note under the person's name, or citation text on the name that prints as a paragraph." }
          },
          "required": ["record"],
          "if": { "required": ["withdraw"] },
          "then": { "required": ["match"], "not": { "anyOf": [{ "required": ["text"] }, { "required": ["cites"] }, { "required": ["replace"] }, { "required": ["after"] }] } },
          "else": { "required": ["text", "cites"], "not": { "required": ["match"] } }
        }
        """;

    /// <summary>One draft_changeset media entry: a media object to create or update, its links, and its portrait mark.</summary>
    public const string MediaEntryJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "description": "One media object, drafted as a createOrUpdateMedia op in an item of its own. On the family page an image whose medium is _PORTRAIT is its person's portrait, small on their card; every other media object prints in the biography section (a landscape image at its full width, a tall one narrower and centered), a person's with their biography and a family's after the couple's.",
          "properties": {
            "xref": { "type": "string", "pattern": "^@[^@]+@$", "description": "An existing media object's xref, or a @New<token>@ placeholder to create one; omit to key a new object by its files." },
            "title": { "type": "string", "minLength": 1, "description": "The object's own title, printed as its caption when no link title overrides it." },
            "files": {
              "type": "array",
              "minItems": 1,
              "description": "The object's files, in full. Required for a new object; omitted for an existing one, its held files are restated unchanged, and an existing object whose held path lies outside media/ is refused.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "path": { "type": "string", "minLength": 1, "description": "The file's path; media/ is prefixed to a relative path that lacks it." },
                  "mediaType": { "type": "string", "minLength": 1, "description": "The MIME type, e.g. image/jpeg." },
                  "medium": { "type": "string", "minLength": 1, "description": "The GEDCOM MEDI value, e.g. photo, or _PORTRAIT." },
                  "title": { "type": "string", "minLength": 1, "description": "The file's own title." }
                },
                "required": ["path", "mediaType"]
              }
            },
            "attachTo": {
              "type": "array",
              "description": "The people and families to link the object to.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "person": { "type": "string", "pattern": "^@[^@]+@$" },
                  "family": { "type": "string", "pattern": "^@[^@]+@$" },
                  "title": { "type": "string", "minLength": 1, "description": "The link's title, overriding the object's." }
                },
                "oneOf": [{ "required": ["person"] }, { "required": ["family"] }]
              }
            },
            "portrait": { "type": "boolean", "description": "true marks every image file of the object MEDI _PORTRAIT; false clears that mark. Refused for an object with no image." }
          },
          "anyOf": [{ "required": ["files"] }, { "required": ["xref"] }]
        }
        """;

    /// <summary>match_record's persons: every person the record names.</summary>
    public const string RecordPersonsJson = """
        {
          "type": "array",
          "minItems": 1,
          "maxItems": 50,
          "items": {
            "type": "object",
            "additionalProperties": false,
            "properties": {
              "role": { "type": "string", "minLength": 1, "description": "The record's own label for the person, e.g. \"head\", \"wife\", \"son\", \"survivor\", \"deceased\". Free text, echoed back." },
              "name": { "type": "string", "minLength": 1, "description": "The name as the record spells it." },
              "sex": { "type": "string", "enum": ["M", "F"] },
              "birthYear": { "type": "integer", "minimum": 1, "maximum": 9999 },
              "age": { "type": "integer", "minimum": 0, "maximum": 120, "description": "Age as the record states it; needs event.date with a year, which gives birthYear = event year minus age. Give birthYear or age, not both, and age or minAge, not both." },
              "minAge": { "type": "integer", "minimum": 1, "maximum": 120, "description": "The youngest this person can be at the event, as the record shows: e.g. 21 for a grantor, 14 for a witness. The caller states it; a candidate too young on every reading of the dates gets a minAge contradiction." },
              "birthPlace": { "type": "string", "minLength": 1 },
              "deathYear": { "type": "integer", "minimum": 1, "maximum": 9999, "description": "The death year the record states, e.g. on a death record or obituary. Marks the person deceased: a candidate's death more than 2 years from it is a recordDeathYear contradiction." },
              "deceased": { "type": "boolean", "description": "True when the record shows this person dead at the event's date, as an inventory, administration, gravestone or obituary does. A candidate who died before the event then fits, and one shown alive more than a year after the death is an aliveAfter contradiction." },
              "maidenName": { "type": "string", "minLength": 1, "description": "The maiden name the record states. Kept with the record; not yet scored." },
              "xref": { "type": "string", "pattern": "^@[^@]+@$", "description": "The tree person this record person is already bound to. match_record reports them as single on this xref and uses the binding to score the record's other people." },
              "placeholder": { "type": "string", "pattern": "^@New[A-Za-z0-9_]+@$", "description": "The finding's new person (a draft.people placeholder) who stands for this record person. Never scored; draft_correlation binds through it, and correlate_finding replaces it with the tree xref the placeholder is bound to." }
            },
            "required": ["name"]
          },
          "description": "Every person the record names."
        }
        """;

    /// <summary>match_record's relationships, by index into persons.</summary>
    public const string RecordRelationshipsJson = """
        {
          "type": "array",
          "items": {
            "type": "object",
            "additionalProperties": false,
            "properties": {
              "type": { "type": "string", "enum": ["spouse-of", "child-of", "parent-of", "sibling-of"] },
              "from": { "type": "integer", "minimum": 0 },
              "to": { "type": "integer", "minimum": 0 }
            },
            "required": ["type", "from", "to"]
          },
          "description": "Relationships the record itself states, by index into persons: for child-of, from is the child of to; for parent-of, from is a parent of to; spouse-of and sibling-of are symmetric."
        }
        """;

    /// <summary>match_record's event: the record's own date and place.</summary>
    public const string RecordEventJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "date": { "type": "string", "minLength": 1, "description": "The GEDCOM 7 date of the record's own event, e.g. \"1880\" or \"12 JUN 1880\". Must contain a year." },
            "place": { "type": "string", "minLength": 1 },
            "type": { "type": "string", "minLength": 1, "description": "Free text, e.g. \"census\" or \"obituary\". Context only; never scored." }
          }
        }
        """;

    /// <summary>The record a finding was read from, exactly as match_record takes it.</summary>
    public static readonly string RecordJson = SchemaComposer.Compose("""
        {
          "type": "object",
          "additionalProperties": false,
          "description": "The record as match_record input: its persons, the relationships it states, and its own event. match_record answers each person with a verdict: single (a match the name and at least one of lifespan, place or kin support), weak (a lead on the name alone, or someone the tree does not hold as a bound person's relative of the stated kind), candidates, or none.",
          "properties": {},
          "required": ["persons"]
        }
        """, AddRecordProperties);

    /// <summary>Adds persons, relationships and event to a schema's properties.</summary>
    public static void AddRecordProperties(JsonNode schema)
    {
        var properties = schema["properties"]!;
        properties["persons"] = JsonNode.Parse(RecordPersonsJson);
        properties["relationships"] = JsonNode.Parse(RecordRelationshipsJson);
        properties["event"] = JsonNode.Parse(RecordEventJson);
    }
}
