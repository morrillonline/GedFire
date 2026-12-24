using System.Text.Json.Nodes;
using GedFire.Schemas;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The advertised input and output schemas of the changeset tools. validate_changeset
// extends the shared pair with its optional cards argument and pointsPreview result.
// ---------------------------------------------------------------------------

static class ChangesetToolSchemas
{
    public const string InputSchemaJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "changesetPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "The changeset JSON file (see describe_changeset_ops)."
            },
            "items": {
              "type": "string",
              "minLength": 1,
              "pattern": "^(all|[0-9]+(,[0-9]+)*)$",
              "description": "\"all\", or item numbers such as \"1,3\". A newSources group only an excluded item cites is left out too."
            }
          },
          "required": ["changesetPath", "items"]
        }
        """;

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "description": "The full result, or -- when reportPath was given without verbose -- a digest of its counts, with the full result in the report file.",
          "properties": {
            "success": {
              "type": "boolean",
              "description": "Whether validation (and, for apply_changeset, the write) succeeded. false means errors explains why, and the file -- if any -- is untouched."
            },
            "log": {
              "type": "array",
              "items": { "type": "string" },
              "description": "Human-readable trace of what was checked or applied, in order. Absent from the digest; the report file holds it."
            },
            "errors": {
              "type": "array",
              "items": { "type": "string" },
              "description": "Validation or verification failures. Non-empty only when success is false. Absent from the digest; the report file holds it."
            },
            "deltas": {
              "type": "object",
              "additionalProperties": { "type": "integer" },
              "description": "Signed per-record-tag count changes actually written, e.g. {\"INDI\": 1}. Empty for validate_changeset, and for an apply_changeset run whose ops were all no-ops."
            },
            "mintedXrefs": {
              "type": "object",
              "additionalProperties": { "type": "string" },
              "description": "Placeholder to the xref created or reused. Empty for validate_changeset; not in the digest."
            },
            "copiedSources": {
              "type": "object",
              "additionalProperties": { "type": "string" },
              "description": "Shared source xref to the copy, or identical existing source, used in its place. Empty for validate_changeset; not in the digest."
            },
            "items": {
              "type": "array",
              "items": { "type": "integer" },
              "description": "Digest only: the changeset item numbers the run selected."
            },
            "errorCount": { "type": "integer", "description": "Digest only: how many errors the report file holds." },
            "logCount": { "type": "integer", "description": "Digest only: how many log lines the report file holds." },
            "mintedXrefCount": { "type": "integer", "description": "Digest only: how many records the run minted; the report file names them." },
            "reportWrittenTo": {
              "type": ["string", "null"],
              "description": "The full path the result was also written to when reportPath was given, else null. A report that could not be written is noted in log and does not change the outcome."
            },
            "stripOnly": {
              "type": "boolean",
              "description": "True when every selected op is deleteCitationText: only quoted text is removed."
            },
            "strippedCitations": { "type": "integer", "description": "With stripOnly: how many citations lose their quoted text." },
            "strippedCharacters": { "type": "integer", "description": "With stripOnly: how many characters of quoted text are removed in all." },
            "pageOnly": {
              "type": "boolean",
              "description": "True when every selected op is deleteCitationPagePart: only parts of pages are removed."
            },
            "pagesChanged": { "type": "integer", "description": "With pageOnly: how many citation pages are rewritten." },
            "findingsMarked": {
              "type": "array",
              "items": { "type": "string" },
              "description": "apply_changeset with findingPaths only: the finding files that gained a consumed entry. Empty when the GEDCOM was written but the files could not be marked; log says why."
            },
            "earned": {
              "type": "array",
              "description": "With earned: every card the changeset earns, in xref order. Not in the digest.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "cardKey": { "type": "string", "description": "xref|class, as select_targets writes it, or the key of the matching drawn card." },
                  "class": { "type": "string", "enum": ["new-parent", "new-spouse", "new-child", "enrich-person", "biography"] },
                  "xref": { "type": "string", "description": "The card's subject: for validate_changeset, the placeholder token of a person the changeset creates; for apply_changeset, the minted xref." },
                  "points": { "type": "integer", "description": "select_targets' points plus difficulty bonus, or a matching drawn card's price." },
                  "wrote": { "type": "string", "description": "The fact, note or link that earns the card." },
                  "family": { "type": "string", "description": "For new-child, the family the child joined; for a drawn card, its family when it gave one." },
                  "gap": { "type": "string", "description": "A drawn card's gap, when it gave one." }
                },
                "required": ["cardKey", "class", "xref", "points", "wrote"]
              }
            },
            "earnedTotal": { "type": "integer", "description": "Only with earned: true: the sum of earned[].points. Also in the digest." }
          },
          "required": ["success", "reportWrittenTo"]
        }
        """;

    /// <summary>The input schema with the optional <c>reportPath</c> and <c>overwrite</c> arguments.</summary>
    public static readonly string InputSchemaWithReportJson = SchemaComposer.Compose(InputSchemaJson, AddReportProperties);

    static void AddReportProperties(JsonNode schema)
    {
        schema["properties"]!["reportPath"] = JsonNode.Parse("""
            {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "Write the full result to this file and return a digest (verbose: true for both). The folder must exist; an existing file needs overwrite."
            }
            """);
        schema["properties"]!["overwrite"] = JsonNode.Parse("""
            {
              "type": "boolean",
              "description": "Replace an existing file at reportPath. Default false."
            }
            """);
        schema["properties"]!["verbose"] = JsonNode.Parse("""
            {
              "type": "boolean",
              "description": "With reportPath, return the full result inline as well as writing the file, instead of the digest. Default false; ignored without reportPath."
            }
            """);
    }

    /// <summary>The input schema with the optional <c>after</c> argument check_plausibility adds.</summary>
    public static readonly string InputSchemaWithAfterJson = SchemaComposer.Compose(InputSchemaJson, AddAfterProperty);

    static void AddAfterProperty(JsonNode schema) =>
        schema["properties"]!["after"] = JsonNode.Parse(PriorChangesets.SchemaJson);

    const string EarnedJson = """
        {
          "type": "boolean",
          "description": "Add earned and earnedTotal: every research card the changeset earns by what it writes, drawn or not, priced as select_targets prices it. A drawn card in cards lends a matching earned card its price. Default false."
        }
        """;

    const string ScopeXrefsJson = """
        {
          "type": "array",
          "minItems": 1,
          "maxItems": 5000,
          "items": { "type": "string", "pattern": "^@[^@]+@$", "minLength": 3 },
          "description": "With earned, in place of studySurnames: a study's people by xref; only they, and new people linked to them, earn cards."
        }
        """;

    /// <summary>Adds earned and the study scope that limits it; <paramref name="studySurnames"/> describes studySurnames for the tool.</summary>
    static void AddEarnedProperties(JsonNode schema, string studySurnames)
    {
        schema["properties"]![EarnedArgument.Name] = JsonNode.Parse(EarnedJson);
        schema["properties"]![StudyScopeArgument.Name] = JsonNode.Parse($$"""
            {
              "type": "array",
              "minItems": 1,
              "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
              "description": {{System.Text.Json.JsonSerializer.Serialize(studySurnames)}}
            }
            """);
        schema["properties"]![StudyScopeArgument.PeopleName] = JsonNode.Parse(ScopeXrefsJson);
    }

    /// <summary>apply_changeset's input schema: the report arguments, and earned with its study scope.</summary>
    public static readonly string InputSchemaWithEarnedJson = SchemaComposer.Compose(InputSchemaJson, schema =>
    {
        AddReportProperties(schema);
        AddEarnedProperties(schema,
            "With earned: a surname study's surnames; only cards in its scope are earned.");
    });

    /// <summary>One research card, in validate_changeset's cards and in a cards file.</summary>
    public const string CardJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "xref": { "type": "string", "pattern": "^@[^@]+@$", "description": "The card subject's xref." },
            "class": { "type": "string", "description": "enrich-person, new-parent, new-spouse, new-child or biography (select_targets' card type, case and spacing ignored)." },
            "gap": { "type": "string", "description": "For enrich-person: enrich-birth, enrich-death or enrich-marriage, optionally -date or -place; omit or enrich-fact for a whole Enrich person card." },
            "name": { "type": "string", "description": "enrich-person: the subject's name. New-person cards: the exact name the created person must carry." },
            "family": { "type": "string", "pattern": "^@[^@]+@$", "description": "For new-child: the only family whose new child closes the card." },
            "points": { "type": "integer", "minimum": 0, "description": "Points; for a card naming no single fact, points per gap closed." },
            "bonus": { "type": "integer", "minimum": 0, "description": "The card's difficulty bonus, added once to a card that names no single fact; ignored for other cards, whose points already include it." }
          },
          "required": ["xref", "class", "points"]
        }
        """;

    /// <summary>The input schema with the optional <c>cards</c> argument validate_changeset adds.</summary>
    public static readonly string InputSchemaWithCardsJson = SchemaComposer.Compose(InputSchemaJson, schema =>
    {
        AddReportProperties(schema);
        AddAfterProperty(schema);
        schema["properties"]!["cardsPath"] = JsonNode.Parse("""
            {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "A file holding {\"cards\": [...]}, in place of cards."
            }
            """);
        schema["properties"]!["cards"] = JsonNode.Parse("""
            {
              "type": "array",
              "description": "Research cards being worked; the result gains pointsPreview: which this changeset closes by what it writes, and why others stay open."
            }
            """);
        schema["properties"]!["cards"]!["items"] = JsonNode.Parse(CardJson);
        AddEarnedProperties(schema,
            "A surname study's surnames; cards outside its scope are never closed or earned.");
    });

    /// <summary>The <c>pointsPreview</c> schema, shared by every tool that prices a changeset against cards.</summary>
    public const string PointsPreviewJson = """
            {
              "type": "object",
              "additionalProperties": false,
              "description": "Present only when cards were given.",
              "properties": {
                "closed": { "type": "array", "items": { "type": "object", "additionalProperties": false,
                  "properties": { "cardKey": { "type": "string" }, "points": { "type": "integer" }, "wrote": { "type": "string", "description": "The fact or relationship the changeset wrote that closes the card." }, "family": { "type": "string", "description": "The card's family; present only when the card gave one." } },
                  "required": ["cardKey", "points", "wrote"] } },
                "notClosed": { "type": "array", "items": { "type": "object", "additionalProperties": false,
                  "properties": { "cardKey": { "type": "string" }, "reason": { "type": "string" }, "family": { "type": "string", "description": "The card's family; present only when the card gave one." } },
                  "required": ["cardKey", "reason"] } },
                "subjectMismatch": { "type": "array", "items": { "type": "object", "additionalProperties": false,
                  "properties": { "cardKey": { "type": "string" }, "cardSubject": { "type": "string" }, "appliedName": { "type": "string" } },
                  "required": ["cardKey", "cardSubject", "appliedName"] } },
                "total": { "type": "integer", "description": "Points of the closed cards." }
              },
              "required": ["closed", "notClosed", "subjectMismatch", "total"]
            }
            """;

    /// <summary>The output schema with the optional <c>pointsPreview</c> validate_changeset returns when cards are given.</summary>
    public static readonly string OutputSchemaWithPreviewJson = SchemaComposer.Compose(OutputSchemaJson, schema =>
    {
        schema["properties"]!["pointsPreview"] = JsonNode.Parse(PointsPreviewJson);
        schema["properties"]!["pointsPreviewTotal"] = JsonNode.Parse("""
            { "type": "integer", "description": "Digest only, and only when cards were given: pointsPreview's total; the report file holds the full preview." }
            """);
    });
}
