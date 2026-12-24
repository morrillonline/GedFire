using System.Text.Json.Nodes;

namespace GedFire.Schemas;

// ---------------------------------------------------------------------------
// The correlation edit: one entry per finding saying what correlation decided,
// which draft_correlation drafts and correlate_finding applies. Its facts,
// relations and argument are the finding contract's own fragments, so the two
// cannot drift apart. Self-contained (no $ref), so a tool input can embed it.
// ---------------------------------------------------------------------------

public static class CorrelationSchemas
{
    const string EntryJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "description": "What correlation decided for one finding. A match carries its argument and the changes to the finding's draft; an unmatched entry takes only id, verdict and reason. correlate_finding refuses an entry still marked draft. The same entry corrects a finding after review: source, extract, factEdits and argumentEdits change what the finding holds, and reason says why.",
          "properties": {
            "id": { "type": "string", "minLength": 1, "description": "The finding's draft.id, which names its file (<id>.json)." },
            "draft": { "type": "boolean", "description": "true on an entry draft_correlation proposed and the agent has not finished; correlate_finding refuses it. Remove it, or set it false, once every to-do is settled." },
            "todos": {
              "type": "array",
              "description": "What only the agent can decide, each with a stable code. Never written to the finding.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": { "code": { "type": "string" }, "message": { "type": "string" } },
                "required": ["code", "message"]
              }
            },
            "verdict": { "type": "string", "enum": ["match", "unmatched"], "description": "match: the record is about draft.target. unmatched: it is about nobody in the tree, and nothing is drafted from it." },
            "reason": { "type": "string", "minLength": 1, "pattern": "^[^\\r\\n]*\\S[^\\r\\n]*$", "description": "Why the edit is made, one line. correlate_finding returns it with the finding for the caller's log and never writes it." },
            "argument": { "type": "object", "description": "A match's identity argument (describe_schemas argument), written to the finding. Required unless the finding already holds one, which is then kept." },
            "argumentEdits": {
              "type": "object",
              "minProperties": 1,
              "additionalProperties": false,
              "description": "Changes to single parts of the argument the finding holds, in place of restating it in argument; never with argument. The edited argument is held to the argument's own rules.",
              "properties": {
                "anchors": { "type": "object", "description": "Anchors by their index as read: an anchor replaces that one, null removes it.", "propertyNames": { "pattern": "^(0|[1-9][0-9]*)$" }, "additionalProperties": {} },
                "addAnchors": { "type": "array", "minItems": 1, "description": "Anchors added after the others; one the argument holds is not added twice.", "items": {} },
                "exclusions": { "type": "object", "description": "Exclusions by their index as read: an exclusion replaces that one, null removes it.", "propertyNames": { "pattern": "^(0|[1-9][0-9]*)$" }, "additionalProperties": {} },
                "addExclusions": { "type": "array", "minItems": 1, "description": "Exclusions added after the others; one the argument holds is not added twice.", "items": {} },
                "identity": { "type": "string", "minLength": 1, "pattern": "^[^\\r\\n]*\\S[^\\r\\n]*$", "description": "The survey, rewritten." },
                "cautions": { "type": ["string", "null"], "minLength": 1, "pattern": "^[^\\r\\n]*\\S[^\\r\\n]*$", "description": "The conflicts weighed, rewritten; null removes them." },
                "difficulty": { "enum": ["low", "medium", "high", null] }
              }
            },
            "target": { "type": "string", "pattern": "^@[^@]+@$", "description": "Re-aims draft.target.xref at this tree person; the card stays." },
            "source": {
              "type": "object",
              "minProperties": 1,
              "additionalProperties": false,
              "description": "Corrections to draft.source, held to the rules validate_finding applies to a source; null removes author, publication, locator, accessed or ref.",
              "properties": {
                "class": { "type": "string", "enum": ["original", "image copy", "derivative", "authored", "user-contributed"] },
                "information": { "type": "string", "enum": ["primary", "secondary", "undetermined"] },
                "locator": { "type": ["string", "null"], "minLength": 1 },
                "accessed": { "type": ["string", "null"], "minLength": 1 },
                "name": { "type": "string", "minLength": 1 },
                "author": { "type": ["string", "null"], "minLength": 1 },
                "publication": { "type": ["string", "null"], "minLength": 1 },
                "ref": { "type": ["string", "null"], "pattern": "^@[^@]+@$" }
              }
            },
            "extract": { "type": "string", "minLength": 1, "description": "The extract with text added. It must hold every part of the extract the finding holds, the runs between ellipses (…), word for word, so a correction never drops evidence. Applied after extractEdits." },
            "extractEdits": {
              "type": "array",
              "minItems": 1,
              "description": "Misread or unread spans of the extract (such as \"[?] dwelling\") replaced by the image's reading, in order. Each replace must occur in the extract exactly once. Needs reason; correlate_finding returns the extract before and after with it.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "replace": { "type": "string", "minLength": 1, "description": "The text the extract holds, occurring in it exactly once." },
                  "with": { "type": "string", "description": "The reading that replaces it." }
                },
                "required": ["replace", "with"]
              }
            },
            "search": { "description": "The search that found the finding's record, in the finding's own shape (hits at least 1): it sets draft.search, replacing any the finding holds. Needs reason. Refused, like any entry, for a dead end, whose id comes from its search." },
            "factEdits": {
              "type": "object",
              "description": "Changes to draft.facts, keyed by each fact's index as read; null removes a field, and null in place of the changes removes the fact (not with drop on a finding already correlated). cites sets the commentary of the fact's cites by their index.",
              "propertyNames": { "pattern": "^(0|[1-9][0-9]*)$" },
              "additionalProperties": {
                "anyOf": [{ "type": "null" }, {
                "type": "object",
                "minProperties": 1,
                "additionalProperties": false,
                "properties": {
                  "replaceHeld": { "type": ["string", "null"], "minLength": 1 },
                  "withdraw": { "type": ["string", "null"], "minLength": 1 },
                  "citeOnly": { "type": ["boolean", "null"] },
                  "replacedCitations": { "enum": ["keep", "drop", null] },
                  "commentary": { "type": ["string", "null"], "minLength": 1, "pattern": "^[^\\r\\n]*$" },
                  "quay": { "type": ["integer", "null"], "minimum": 0, "maximum": 3 },
                  "class": { "enum": ["original", "image copy", "derivative", "authored", "user-contributed", null] },
                  "information": { "enum": ["primary", "secondary", "undetermined", null] },
                  "excerpt": { "type": ["string", "null"], "minLength": 1 },
                  "date": { "type": ["string", "null"], "minLength": 1 },
                  "place": { "type": ["string", "null"], "minLength": 1 },
                  "value": { "type": ["string", "null"], "minLength": 1 },
                  "record": { "type": "string", "pattern": "^@[^@]+@$" },
                  "cites": { "$comment": "cite edits" }
                }
                }]
              }
            },
            "relationEdits": {
              "type": "object",
              "description": "Changes to draft.relations, keyed by each relation's index as read: its quay, its commentary (null removes it), and cites, the commentary of its cites by their index.",
              "propertyNames": { "pattern": "^(0|[1-9][0-9]*)$" },
              "additionalProperties": {
                "type": "object",
                "minProperties": 1,
                "additionalProperties": false,
                "properties": {
                  "quay": { "type": "integer", "minimum": 0, "maximum": 3 },
                  "commentary": { "type": ["string", "null"], "minLength": 1, "pattern": "^[^\\r\\n]*$" },
                  "cites": { "$comment": "cite edits" }
                }
              }
            },
            "facts": { "type": "array", "description": "Facts added to the draft, in the finding's own shape; one the draft holds is not added twice." },
            "relations": { "type": "array", "description": "Relations added to the draft, in the finding's own shape; one for a link the draft holds adds its new cites to that link and replaces its commentary." },
            "bind": { "type": "object", "description": "A placeholder to the tree record it is, rewritten everywhere in the draft.", "propertyNames": { "pattern": "^@New[A-Za-z0-9_]+@$" }, "additionalProperties": { "type": "string", "pattern": "^@[^@]+@$", "not": { "pattern": "^@New[A-Za-z0-9_]+@$" } } },
            "rename": { "type": "object", "description": "A placeholder to the placeholder another finding declares for the same new person.", "propertyNames": { "pattern": "^@New[A-Za-z0-9_]+@$" }, "additionalProperties": { "type": "string", "pattern": "^@New[A-Za-z0-9_]+@$" } },
            "drop": { "type": "array", "description": "New people or new families removed with their facts and relations; a new family left with no relation goes too.", "items": { "type": "string", "pattern": "^@New[A-Za-z0-9_]+@$" } },
            "people": {
              "type": "object",
              "description": "A new person's corrected name or sex; a placeholder the draft does not declare creates that person (name and sex required), whom a relation must link.",
              "propertyNames": { "pattern": "^@New[A-Za-z0-9_]+@$" },
              "additionalProperties": {
                "type": "object",
                "minProperties": 1,
                "additionalProperties": false,
                "properties": { "name": { "type": "string", "pattern": "/" }, "sex": { "enum": ["M", "F"] } }
              }
            },
            "notDuplicateOf": { "type": "object", "description": "Tree people already confirmed not to be the new person, set on the relation that creates them.", "propertyNames": { "pattern": "^@New[A-Za-z0-9_]+@$" }, "additionalProperties": { "type": "array", "minItems": 1, "items": { "type": "string", "pattern": "^@[^@]+@$" } } },
            "settleGaps": { "type": "array", "description": "Exact draftGaps texts this correlation settled.", "items": { "type": "string", "minLength": 1 } },
            "openGaps": { "type": "array", "description": "Gaps left open rather than guessed.", "items": { "type": "string", "minLength": 1 } }
          },
          "required": ["id"],
          "allOf": [
            {
              "if": { "properties": { "draft": { "const": true } }, "required": ["draft"] },
              "else": { "required": ["verdict"], "properties": { "argument": {} } }
            },
            {
              "if": { "properties": { "verdict": { "const": "unmatched" } }, "required": ["verdict"] },
              "then": { "propertyNames": { "enum": ["id", "draft", "todos", "verdict", "reason"] } }
            },
            { "not": { "required": ["argument", "argumentEdits"] } },
            { "dependentRequired": { "search": ["reason"], "extractEdits": ["reason"] } }
          ]
        }
        """;

    // The commentary of a fact's or relation's cites, by their index as read.
    const string CiteEditsJson = """
        {
          "type": "object",
          "description": "The item's cites by their index as read: commentary sets the cite's commentary, null removes it.",
          "propertyNames": { "pattern": "^(0|[1-9][0-9]*)$" },
          "additionalProperties": {
            "type": "object",
            "minProperties": 1,
            "additionalProperties": false,
            "properties": { "commentary": { "type": ["string", "null"], "minLength": 1, "pattern": "^[^\\r\\n]*$" } }
          }
        }
        """;

    /// <summary>The correlation edit document: <c>{"entries": [...]}</c>.</summary>
    public static JsonObject Correlation()
    {
        var entry = JsonNode.Parse(EntryJson)!.AsObject();
        var finding = JsonNode.Parse(FindingSchemas.FindingJson)!["properties"]!;
        var argument = JsonNode.Parse(FindingSchemas.ArgumentJson)!["properties"]!;
        var properties = entry["properties"]!;
        properties["facts"]!["items"] = finding["facts"]!["items"]!.DeepClone();
        properties["relations"]!["items"] = finding["relations"]!["items"]!.DeepClone();
        var search = finding["search"]!.DeepClone().AsObject();
        search["description"] = properties["search"]!["description"]!.DeepClone();
        search["properties"]!["hits"]!["minimum"] = 1;
        properties["search"] = search;
        entry["allOf"]![0]!["else"]!["properties"]!["argument"] = JsonNode.Parse(FindingSchemas.ArgumentJson);
        properties["factEdits"]!["additionalProperties"]!["anyOf"]![1]!["properties"]!["cites"] = JsonNode.Parse(CiteEditsJson);
        properties["relationEdits"]!["additionalProperties"]!["properties"]!["cites"] = JsonNode.Parse(CiteEditsJson);
        var edits = properties["argumentEdits"]!["properties"]!;
        foreach (var (list, added) in new[] { ("anchors", "addAnchors"), ("exclusions", "addExclusions") })
        {
            var item = argument[list]!["items"]!;
            edits[list]!["additionalProperties"] = new JsonObject { ["anyOf"] = new JsonArray(item.DeepClone(), new JsonObject { ["type"] = "null" }) };
            edits[added]!["items"] = item.DeepClone();
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["additionalProperties"] = false,
            ["description"] = "A correlation edit: one entry per finding, by id. draft_correlation writes it with each entry marked draft; correlate_finding applies it once the agent has finished every entry.",
            ["properties"] = new JsonObject
            {
                ["entries"] = new JsonObject { ["type"] = "array", ["minItems"] = 1, ["items"] = entry },
            },
            ["required"] = new JsonArray("entries"),
        };
    }
}
