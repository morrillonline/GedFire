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
          "description": "What correlation decided for one finding. A match carries its argument and the changes to the finding's draft; an unmatched entry takes only id and verdict. correlate_finding refuses an entry still marked draft.",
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
            "argument": { "type": "object", "description": "A match's identity argument (describe_schemas argument), written to the finding." },
            "target": { "type": "string", "pattern": "^@[^@]+@$", "description": "Re-aims draft.target.xref at this tree person; the card stays." },
            "factEdits": {
              "type": "object",
              "description": "Changes to draft.facts, keyed by each fact's index as read; null removes the field.",
              "propertyNames": { "pattern": "^(0|[1-9][0-9]*)$" },
              "additionalProperties": {
                "type": "object",
                "minProperties": 1,
                "additionalProperties": false,
                "properties": {
                  "replaceHeld": { "type": ["string", "null"], "minLength": 1 },
                  "withdraw": { "type": ["string", "null"], "minLength": 1 },
                  "citeOnly": { "type": ["boolean", "null"] },
                  "replacedCitations": { "enum": ["keep", "drop", null] },
                  "commentary": { "type": ["string", "null"], "minLength": 1, "pattern": "^[^\\r\\n]*$" }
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
              "then": { "propertyNames": { "enum": ["id", "draft", "todos", "verdict"] } }
            },
            {
              "if": { "properties": { "verdict": { "const": "match" }, "draft": { "const": false } }, "required": ["verdict"] },
              "then": { "required": ["argument"] }
            }
          ]
        }
        """;

    /// <summary>The correlation edit document: <c>{"entries": [...]}</c>.</summary>
    public static JsonObject Correlation()
    {
        var entry = JsonNode.Parse(EntryJson)!.AsObject();
        var finding = JsonNode.Parse(FindingSchemas.FindingJson)!["properties"]!;
        var properties = entry["properties"]!;
        properties["facts"]!["items"] = finding["facts"]!["items"]!.DeepClone();
        properties["relations"]!["items"] = finding["relations"]!["items"]!.DeepClone();
        entry["allOf"]![0]!["else"]!["properties"]!["argument"] = JsonNode.Parse(FindingSchemas.ArgumentJson);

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
