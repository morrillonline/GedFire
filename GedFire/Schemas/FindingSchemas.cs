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
          "description": "Why this person and not a same-named rival; shown to the reviewer, never applied. Needs an anchor and a survey; each exclusion names a rival and a contradiction or fact; A4 anchors alone support no new relation, person or family fact.",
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
                      "class": { "type": "string", "enum": ["A1", "A2", "A3", "A4"], "description": "A1 stated relationship to a matched person; A2 household maps onto a known family; A3 spouse's name matches; A4 name, place and date only." },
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
            "purpose": { "type": "string", "enum": ["biography", "dead-end"], "description": "biography: cited by a biography note, so facts are optional. dead-end: a search that found nothing; holds search and no claims." },
            "search": {
              "type": "object",
              "additionalProperties": false,
              "description": "The search that found the record, or on a dead end found nothing (required there). Shown to the reviewer only.",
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
            "extract": { "type": "string", "description": "The record's words, verbatim: the reviewer's evidence. Not copied into citations." },
            "source": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "ref": { "type": "string", "pattern": "^@[^@]+@$", "description": "Xref of the existing source to cite, when several share a title and author." },
                "name": { "type": "string", "description": "The collection, e.g. \"Find a Grave\"; an existing source of that title and author is reused." },
                "author": { "type": "string" },
                "publication": { "type": "string", "minLength": 1, "description": "Place, publisher and year, written on a new source record only when every finding of the collection that gives them agrees. Keep them out of the locator." },
                "url": { "type": "string", "description": "Written on the source record only when every finding of the collection gives the same one." },
                "itemUrl": { "type": "string", "description": "Web address of the item read, linked from the citation. Keep it out of the locator." },
                "itemTitle": { "type": "string", "minLength": 1, "description": "The item's title or description, held with itemUrl and printed in the full note." },
                "locator": { "type": "string", "minLength": 1, "description": "The location within the source, copied into each citation's page. Omit only to add to a held page-less citation with citeOnly." },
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
                  "fact": { "type": "string", "description": "GEDCOM tag, e.g. BIRT, DEAT, MARR (see describe_changeset_ops). Family events go on the family." },
                  "date": { "type": "string", "description": "A GEDCOM 7 date, e.g. \"1 JUN 1840\", \"ABT 1840\", \"BET 1840 AND 1845\" or \"FROM 1840 TO 1845\"; case is ignored. A repeatable tag is matched by date; a new date adds an instance." },
                  "place": { "type": "string" },
                  "value": { "type": "string", "description": "Text payload, e.g. a NAME \"Ralph /Morrill/\" or OCCU \"husbandman\". NAME and SEX take no date or place. An OCCU date names no day. An event takes only \"Y\" (it happened), with no date or place." },
                  "allowSurnameChange": { "type": "boolean", "description": "Explicit permission for this NAME value to change the existing person's surname; default false. Only applies to NAME assertions with a value." },
                  "quay": { "type": "integer", "minimum": 0, "maximum": 3 },
                  "class": { "type": "string", "enum": ["original", "image copy", "derivative", "authored", "user-contributed"], "description": "Overrides the source's class for this fact." },
                  "information": { "type": "string", "enum": ["primary", "secondary", "undetermined"], "description": "Overrides the source's information class for this fact." },
                  "excerpt": { "type": "string", "description": "Words of extract supporting this fact, verbatim. Each grade needs its own excerpt." },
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
                  "replacedCitations": { "type": "string", "enum": ["keep", "drop"], "description": "Citations of a replaced value: keep when the new one refines it, drop when it contradicts. NAME refuses keep." },
                  "citeOnly": { "type": "boolean", "description": "Only add this finding's citation to a fact the record already holds. date and place then select the instance when the record has several." },
                  "replacesPage": { "type": "string", "minLength": 1, "description": "With citeOnly: the page of a held citation that source.locator corrects." },
                  "replaceHeld": { "type": "string", "minLength": 1, "description": "Reason to overwrite the held value. Without it, a contradicting value graded as high or higher is kept and reported open." },
                  "withdraw": { "type": "string", "minLength": 1, "description": "Reason to delete the held fact and its citations; date, place and value select it." },
                  "cites": {
                    "type": "array",
                    "description": "Other findings that also support this fact (in this draft, or <id>.json beside this file); each adds a citation.",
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
                  "commentary": { "type": "string", "minLength": 1, "pattern": "^[^\\r\\n]*$", "description": "A sentence or two on the evidence, printed in the fact's footnote. No record ids." },
                  "commentaryOnly": { "type": "boolean", "description": "Add only commentary, citing no source, to the held fact date and place select." }
                },
                "required": ["record", "fact"],
                "if": { "properties": { "commentaryOnly": { "const": true } }, "required": ["commentaryOnly"] },
                "then": { "required": ["commentary"] },
                "else": { "required": ["quay"] }
              }
            },
            "existingPeople": {
              "type": "array",
              "description": "Existing people bound by xref without asserting a relationship.",
              "items": { "type": "string", "pattern": "^@[^@]+@$" }
            },
            "people": {
              "type": "array",
              "description": "New people, each with a placeholder; a relation must link each one.",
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
            "corrections": {
              "type": "array",
              "description": "Changes to held citations and source records, justified by this finding and citing nothing.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "kind": { "enum": ["remove-citation", "comment-citation", "correct-source", "correct-text"] },
                  "reason": { "type": "string", "minLength": 1, "description": "Why, for the reviewer." },
                  "source": { "type": "string", "description": "The cited or corrected source's xref; @VOID@ removes commentary that cites none." },
                  "record": { "type": "string", "description": "Citation kinds: the person or family holding the citation." },
                  "fact": { "type": "string", "description": "The fact holding it; date and place select the instance." },
                  "date": { "type": "string" },
                  "place": { "type": "string" },
                  "note": { "type": "string", "description": "The start of the text of the note holding it; with fact, a note under that fact." },
                  "recordLevel": { "type": "boolean", "description": "true: the record's own citation, such as a family's." },
                  "page": { "type": "string", "description": "The held page; omit for a citation with none." },
                  "quay": { "type": "integer", "minimum": 0, "maximum": 3, "description": "The held grade, when one page is held at several." },
                  "commentary": { "type": "string", "description": "comment-citation: the comment to set. remove-citation with @VOID@: the text to remove." },
                  "author": { "type": "string", "description": "correct-source; \"\" removes it." },
                  "title": { "type": "string", "description": "correct-source." },
                  "publication": { "type": "string", "description": "correct-source; \"\" removes it." },
                  "abbr": { "type": "string", "description": "correct-source: the short form; \"\" removes it." },
                  "sourceNote": { "type": "string", "description": "correct-source: the source's whole note; \"\" removes it." },
                  "oldText": { "type": "string", "description": "correct-text: the words to replace, found once in the held citation's text." },
                  "newText": { "type": "string", "description": "correct-text: the words in their place." }
                },
                "required": ["kind", "reason", "source"]
              }
            },
            "relations": {
              "type": "array",
              "description": "Links to add, and links or records to remove or merge. Added links are cited on the family; new families use placeholders such as @NewF1@.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "kind": { "type": "string", "enum": ["spouse", "child", "parent", "unlink-child", "unlink-parent", "unlink-spouse", "delete-family", "delete-person", "merge"], "description": "The unlink, delete and merge kinds remove what the tree holds; they take no quay, excerpt, cites or commentary, because a removal op carries no citation." },
                  "person": { "type": "string", "description": "spouse, parent, unlink-parent, unlink-spouse and delete-person: the known person (the child, for the parent kinds). An existing xref, or for an added link a person an earlier relation created." },
                  "spouse": { "type": "string", "description": "spouse and unlink-spouse: the partner, existing or (spouse) declared in people." },
                  "child": { "type": "string", "description": "child and unlink-child: the child, existing or declared in people (an existing person for unlink-child, or for a child with from)." },
                  "parent": { "type": "string", "description": "parent: the parent, existing or declared in people." },
                  "role": { "type": "string", "enum": ["father", "mother"], "description": "parent and unlink-parent: which parent." },
                  "family": { "type": "string", "description": "The family: required for spouse, child, unlink-child, unlink-spouse and delete-family; optional for parent kinds. A placeholder creates one." },
                  "survivor": { "type": "string", "description": "merge: the person or family kept." },
                  "duplicate": { "type": "string", "description": "merge: the record folded into survivor and deleted." },
                  "facts": { "type": "array", "description": "merge: how each conflicting fact is settled.", "items": { "type": "object", "additionalProperties": false, "properties": { "fact": { "type": "string" }, "keep": { "enum": ["survivor", "duplicate", "value"] }, "value": { "type": "string" }, "date": { "type": "string" }, "place": { "type": "string" } }, "required": ["fact"] } },
                  "from": { "type": "string", "description": "child: an existing family the child is moved out of, so the child ends up in family only. The child must be listed in it." },
                  "husb": { "type": "string", "description": "child: father, used only when this relation creates the family." },
                  "wife": { "type": "string", "description": "child: mother, used only when this relation creates the family." },
                  "notDuplicateOf": { "type": "array", "items": { "type": "string" }, "description": "Held relatives confirmed not to be the new person, to get past the duplicate refusal." },
                  "excerpt": { "type": "string", "description": "Words of extract supporting this relation, verbatim. Each grade needs its own excerpt." },
                  "quay": { "type": "integer", "minimum": 0, "maximum": 3, "description": "Required except for the removal kinds and commentaryOnly." },
                  "cites": {
                    "type": "array",
                    "description": "Other findings that also support this link; each adds a citation on the family.",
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
                  "commentary": { "type": "string", "minLength": 1, "pattern": "^[^\\r\\n]*$", "description": "A sentence or two on the evidence, printed in the family's footnote. No record ids." },
                  "commentaryOnly": { "type": "boolean", "description": "Add only commentary, citing no source, to a link the tree already holds." },
                  "replacesPage": { "type": "string", "minLength": 1, "description": "The page of a held family citation that source.locator corrects." }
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
            "properties": { "source": { "required": ["locator", "accessed"], "not": { "anyOf": [{ "required": ["ref"] }, { "required": ["author"] }, { "required": ["publication"] }, { "required": ["url"] }, { "required": ["itemUrl"] }, { "required": ["itemTitle"] }] } }, "target": { "not": { "required": ["name"] } } },
            "not": { "anyOf": [{ "required": ["facts"] }, { "required": ["relations"] }, { "required": ["corrections"] }, { "required": ["people"] }, { "required": ["existingPeople"] }, { "required": ["argument"] }] }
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
          "description": "A note in the author's exact words with the findings that support it, or a withdrawal. A held note is named by enough of its start to be unique.",
          "properties": {
            "record": { "type": "string", "pattern": "^@[^@]+@$", "description": "The person the note is on; for a withdrawal, the person or family holding the note." },
            "text": { "type": "string", "minLength": 1, "description": "The note's full text, as the author wrote it; never joined with another note. Refer to people and sources by name, not record id." },
            "cites": {
              "type": "array",
              "minItems": 1,
              "description": "Supporting findings (in this draft, or <id>.json beside a finding or notes file), each cited at its own grade.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "finding": { "type": "string", "minLength": 1, "description": "The id of the finding cited." },
                  "quay": { "type": "integer", "minimum": 0, "maximum": 3 },
                  "excerpt": { "type": "string", "description": "The words of the cited finding's extract that support this note, quoted word for word from it. It is not copied into the tree." },
                  "commentary": { "type": "string", "minLength": 1, "pattern": "^[^\\r\\n]*$", "description": "A sentence or two on what this cited record shows, printed after its source in the note's footnote. No record ids." },
                  "replacesPage": { "type": "string", "minLength": 1, "description": "The page of a held citation on this note that the finding's locator corrects; text must be the whole held note." }
                },
                "required": ["finding", "quay"]
              }
            },
            "replace": { "type": "string", "minLength": 1, "description": "Start of the held note this one rewrites in place; give its full text and cites." },
            "after": { "type": "string", "minLength": 1, "description": "Start of the note this one follows." },
            "withdraw": { "type": "string", "minLength": 1, "description": "Reason to delete the note match names, with its citations." },
            "match": { "type": "string", "minLength": 1, "description": "With withdraw: start of the paragraph to delete." }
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
          "description": "One media object. A _PORTRAIT image shows on its person's card; other media print in the biography section.",
          "properties": {
            "xref": { "type": "string", "pattern": "^@[^@]+@$", "description": "An existing media object's xref, or a @New<token>@ placeholder to create one; omit to key a new object by its files." },
            "title": { "type": "string", "minLength": 1, "description": "The object's own title, printed as its caption when no link title overrides it." },
            "files": {
              "type": "array",
              "minItems": 1,
              "description": "All the object's files; required for a new one.",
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
              "minAge": { "type": "integer", "minimum": 1, "maximum": 120, "description": "Youngest the person can be at the event, e.g. 21 for a grantor." },
              "birthPlace": { "type": "string", "minLength": 1 },
              "deathYear": { "type": "integer", "minimum": 1, "maximum": 9999, "description": "Death year the record states; marks the person deceased." },
              "deceased": { "type": "boolean", "description": "True when the record shows this person already dead at its date." },
              "maidenName": { "type": "string", "minLength": 1, "description": "The maiden name the record states. Kept with the record; not yet scored." },
              "xref": { "type": "string", "pattern": "^@[^@]+@$", "description": "The tree person this record person is already bound to. match_record reports them as single on this xref and uses the binding to score the record's other people." },
              "placeholder": { "type": "string", "pattern": "^@New[A-Za-z0-9_]+@$", "description": "The finding's placeholder for this person, for draft_correlation and correlate_finding to bind." }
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
          "description": "Stated relationships by index; child-of: from is the child of to; parent-of: from is the parent."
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
