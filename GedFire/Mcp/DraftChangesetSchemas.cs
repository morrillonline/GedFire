using System.Text.Json.Nodes;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The parts of draft_changeset's schemas that serve a package: one changeset
// per person (outFolder), the check of each changeset drafted, and the hashes
// a review lock compares. Kept apart from the tool so its own schema reads as
// the single-changeset contract it began as.
// ---------------------------------------------------------------------------

static class DraftChangesetSchemas
{
    const string InputsJson = """
        {
          "outFolder": {
            "type": "string",
            "minLength": 1,
            "pattern": "\\S",
            "description": "Write one changeset per person into this existing folder. Unready findings and owed biographies are left as open decisions."
          },
          "outPrefix": {
            "type": "string",
            "minLength": 1,
            "pattern": "\\S",
            "description": "With outFolder: what each file name starts with, such as the proposal's name, so two packages can share a folder."
          },
          "check": {
            "type": "boolean",
            "description": "Also validate and plausibility-check each changeset. Default false."
          },
          "cardsPath": {
            "type": "string",
            "minLength": 1,
            "pattern": "\\S",
            "description": "With check: a JSON file holding {\"cards\": [...]}, the same array as cards (gedfire schema cards). Give cards or cardsPath, not both."
          },
          "cards": {
            "type": "array",
            "description": "With check: research cards to price the changesets against."
          },
          "studySurnames": {
            "type": "array",
            "minItems": 1,
            "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
            "description": "Only with cards: the surnames of a surname study, as validate_changeset takes them; a card outside the study's scope is never closed."
          }
        }
        """;

    const string OutputsJson = """
        {
          "changesets": {
            "type": "array",
            "description": "Each changeset written or checked.",
            "items": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "number": { "type": "integer" },
                "target": { "type": "string", "description": "The person the changeset is for. Absent from a changeset drafted to one file from findings aimed at several people." },
                "name": { "type": "string", "description": "That person's recorded name; with outFolder only." },
                "path": { "type": ["string", "null"], "description": "The file written, or null when it was not." },
                "sha256": { "type": ["string", "null"], "description": "Lowercase hex sha256 of the changeset's bytes, as written to path; null when it could not be compiled." },
                "success": { "type": "boolean", "description": "false when errors is non-empty or the check finds an error." },
                "errors": { "type": "array", "items": { "type": "string" }, "description": "Why the changeset could not be compiled or written." },
                "items": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "additionalProperties": false,
                    "properties": { "item": { "type": "integer" }, "target": { "type": "string" }, "ops": { "type": "integer" } },
                    "required": ["item", "target", "ops"]
                  }
                },
                "difficulty": { "type": "string", "enum": ["low", "medium", "high"], "description": "The highest argument.difficulty among the changeset's findings; low when none states one." },
                "cards": { "type": "array", "items": { "type": "string" }, "description": "The cards its findings name in target.card, each once." },
                "findings": {
                  "type": "array",
                  "description": "Hash of the finding's draft and argument, for a review lock.",
                  "items": {
                    "type": "object",
                    "additionalProperties": false,
                    "properties": {
                      "id": { "type": "string" },
                      "sha256": { "type": "string", "description": "sha256 of compact JSON {\"draft\":...,\"argument\":...} as JSON.stringify writes it; argument null when absent." },
                      "file": { "type": "string", "description": "The finding's file, when it came from findingPaths." }
                    },
                    "required": ["id", "sha256"]
                  }
                },
                "decisions": { "type": "array", "description": "The changeset's open decisions. With outFolder, verbose and the report file list every decision of the changeset here.", "items": {} },
                "decisionsSummary": { "type": "string", "description": "Every decision of the changeset, counted by kind." },
                "check": {
                  "type": "object",
                  "additionalProperties": false,
                  "description": "Present only with check: true, on a changeset that was written (or, without outPath or outFolder, compiled).",
                  "properties": {
                    "valid": { "type": "boolean", "description": "validate_changeset's success for the changeset." },
                    "errors": { "type": "array", "items": { "type": "string" }, "description": "validate_changeset's errors, the policy's violations first." },
                    "pointsPreview": {},
                    "plausibility": { "type": "array", "description": "check_plausibility's diagnostics for the changeset.", "items": {} }
                  },
                  "required": ["valid", "errors", "plausibility"]
                }
              },
              "required": ["number", "path", "sha256", "success", "errors", "items", "difficulty", "cards", "findings", "decisions", "decisionsSummary"]
            }
          },
          "briefs": {
            "type": "array",
            "description": "With outFolder: one brief per person owed a biography, to write the life story from. Drafting again with notes that cite the findings owes nothing.",
            "items": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "record": { "type": "string", "description": "The person." },
                "name": { "type": ["string", "null"] },
                "findings": {
                  "type": "array",
                  "description": "What each biography finding no note cites yet records: its id, extract, source and claims, as a changeset's findings table words them.",
                  "items": { "type": "object" }
                },
                "heldNotes": { "type": "array", "items": { "type": "string" }, "description": "The text of each note the tree already holds on the person." }
              },
              "required": ["record", "name", "findings", "heldNotes"]
            }
          }
        }
        """;

    /// <summary>Adds outFolder, outPrefix, check, cards, cardsPath and studySurnames to draft_changeset's input schema.</summary>
    public static void AddInputs(JsonNode schema)
    {
        var properties = schema["properties"]!.AsObject();
        foreach (var (name, property) in JsonNode.Parse(InputsJson)!.AsObject()) properties[name] = property!.DeepClone();
        properties["cards"]!["items"] = JsonNode.Parse(ChangesetToolSchemas.CardJson);
    }

    /// <summary>Adds changesets and briefs to draft_changeset's output schema.</summary>
    public static void AddOutputs(JsonNode schema)
    {
        var properties = schema["properties"]!.AsObject();
        foreach (var (name, property) in JsonNode.Parse(OutputsJson)!.AsObject()) properties[name] = property!.DeepClone();
        var changeset = properties["changesets"]!["items"]!["properties"]!;
        changeset["decisions"]!["items"] = properties["decisions"]!["items"]!.DeepClone();
        changeset["check"]!["properties"]!["pointsPreview"] = JsonNode.Parse(ChangesetToolSchemas.PointsPreviewJson);
        changeset["check"]!["properties"]!["plausibility"]!["items"] = JsonNode.Parse(CheckPlausibilityTool.OutputSchemaJson)!["properties"]!["diagnostics"]!["items"]!.DeepClone();
    }
}
