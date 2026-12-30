using System.Text.Json.Nodes;
using GedCore.Contract;

namespace GedFire.Schemas;

// ---------------------------------------------------------------------------
// The published, versioned JSON Schemas (draft 2020-12) of the finding-file
// and changeset contracts, and of the files the changeset tools read and
// write. A new optional field or enum value bumps a schema's minor version; a
// removal, rename, new required field or tighter constraint bumps its major
// version, and with it the $id.
// ---------------------------------------------------------------------------

/// <summary>One published schema: its name, version, and the document <see cref="SchemaCatalog"/> builds for it.</summary>
public sealed record PublishedSchema(string Name, string Version, string Title, Func<JsonObject> Body)
{
    public string Id => $"{SchemaCatalog.BaseUri}{Name}/{Version.Split('.')[0]}";

    /// <summary>The standalone schema document, self-contained so any off-the-shelf validator can use it.</summary>
    public JsonObject Document()
    {
        var document = new JsonObject
        {
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["$id"] = Id,
            ["title"] = Title,
            ["x-schemaVersion"] = Version,
        };
        foreach (var (key, value) in Body()) document[key] = value?.DeepClone();
        return document;
    }
}

public static class SchemaCatalog
{
    public const string BaseUri = "https://github.com/morrillonline/GedFire/schema/";

    public const string FindingName = "finding";
    public const string FindingFileName = "finding-file";
    public const string RecordName = "record";
    public const string ArgumentName = "argument";
    public const string ChangesetName = "changeset";
    public const string CardsName = "cards";
    public const string ChangesetReportName = "changeset-report";
    public const string DraftReportName = "draft-report";
    public const string CorrelationName = "correlation";

    public static readonly PublishedSchema Finding = new(FindingName, "5.8", "GedFire finding", () => Parse(FindingSchemas.FindingJson));
    public static readonly PublishedSchema Record = new(RecordName, "1.4", "GedFire record", () => Parse(FindingSchemas.RecordJson));
    public static readonly PublishedSchema Argument = new(ArgumentName, "1.2", "GedFire identity argument", () => Parse(FindingSchemas.ArgumentJson));
    public static readonly PublishedSchema FindingFile = new(FindingFileName, "5.10", "GedFire finding file", FindingFileBody);
    public static readonly PublishedSchema Correlation = new(CorrelationName, "1.6", "GedFire correlation edit", CorrelationSchemas.Correlation);

    // The changeset schema's version is the contract version.
    public static readonly PublishedSchema Changeset = new(ChangesetName, ChangesetDialect.SchemaVersion, "GedFire changeset", ChangesetSchemas.Changeset);
    public static readonly PublishedSchema Cards = new(CardsName, "1.1", "GedFire cards file", ChangesetSchemas.Cards);
    public static readonly PublishedSchema ChangesetReport = new(ChangesetReportName, "2.5", "GedFire validate_changeset and apply_changeset report", ChangesetSchemas.ChangesetReport);
    public static readonly PublishedSchema DraftReport = new(DraftReportName, "4.17", "GedFire draft_changeset report", ChangesetSchemas.DraftReport);

    public static readonly IReadOnlyList<PublishedSchema> All =
        [Finding, FindingFile, Record, Argument, Changeset, Cards, ChangesetReport, DraftReport, Correlation];

    public static IEnumerable<string> Names => All.Select(s => s.Name);

    public static PublishedSchema? Find(string name) => All.FirstOrDefault(s => s.Name == name);

    static JsonObject Parse(string json) => JsonNode.Parse(json)!.AsObject();

    static JsonObject FindingFileBody()
    {
        var body = Parse("""
            {
              "type": "object",
              "additionalProperties": false,
              "description": "One finding file. GedFire owns every key but meta, which is the caller's and never read.",
              "properties": {
                "draft": { "anyOf": [{ "$ref": "#/$defs/finding" }, { "type": "null" }], "description": "The draft_changeset findings entry; required once the finding can be drafted. Its id names the file: <id>.json." },
                "argument": { "anyOf": [{ "$ref": "#/$defs/argument" }, { "type": "null" }], "description": "The finding's identity argument, carried unchanged into the changeset." },
                "verdict": { "type": ["string", "null"], "enum": ["match", "unmatched", null], "description": "Correlation's verdict: match (the record is about draft.target; argument required) or unmatched (about nobody in the tree; no argument, and draft_changeset drafts nothing from it). Absent until the finding is correlated." },
                "draftGaps": { "type": ["array", "null"], "items": { "type": "string" }, "description": "What the finding could not place; a non-empty list blocks drafting." },
                "record": { "anyOf": [{ "$ref": "#/$defs/record" }, { "type": "null" }], "description": "The record as match_record input; match_record's findingPath re-matches it." },
                "consumed": {
                  "type": "array",
                  "description": "One entry per apply that wrote the finding's claims to the tree, in apply order; written only by apply_changeset with findingPaths. A finding with an entry is closed: correlate_finding and draft_changeset refuse it.",
                  "items": {
                    "type": "object",
                    "additionalProperties": false,
                    "properties": {
                      "on": { "type": "string", "pattern": "^[0-9]{4}-[0-9]{2}-[0-9]{2}$", "description": "The day of the apply, an ISO date." },
                      "changeset": { "type": "string", "minLength": 1, "description": "The changesetPath as apply_changeset was given it." },
                      "report": { "type": ["string", "null"], "minLength": 1, "description": "The apply's reportPath as given, or null." }
                    },
                    "required": ["on", "changeset", "report"]
                  }
                },
                "meta": { "type": ["object", "null"], "description": "The caller's own workflow state. GedFire never reads, validates or rewrites its content." }
              },
              "allOf": [
                { "if": { "properties": { "verdict": { "const": "match" } }, "required": ["verdict"] }, "then": { "required": ["argument"], "properties": { "argument": { "type": "object" } } } },
                { "if": { "properties": { "verdict": { "const": "unmatched" } }, "required": ["verdict"] }, "then": { "properties": { "argument": { "type": "null" } } } },
                {
                  "if": { "properties": { "draft": { "type": "object", "properties": { "purpose": { "const": "dead-end" } }, "required": ["purpose"] } }, "required": ["draft"] },
                  "then": { "not": { "anyOf": [{ "required": ["verdict"] }, { "required": ["argument"] }, { "required": ["draftGaps"] }, { "required": ["record"] }] } }
                }
              ],
              "$defs": {}
            }
            """);
        var defs = body["$defs"]!.AsObject();
        defs["finding"] = Parse(FindingSchemas.FindingJson);
        defs["argument"] = Parse(FindingSchemas.ArgumentJson);
        defs["record"] = Parse(FindingSchemas.RecordJson);
        return body;
    }
}
