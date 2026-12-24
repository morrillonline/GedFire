using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Policy;
using GedCore.Validate.Evidence;
using GedFire.Gen;
using GedFire.Schemas;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The validate_finding MCP tool: checks finding files (or findings entries)
// without drafting a changeset, so a writer can gate its files before
// draft_changeset. Bound to a document it also resolves every xref; without
// one (gedfire tools call without --input) it checks shape alone. With write
// it creates one new finding file, only when valid; it never writes the
// document.
// ---------------------------------------------------------------------------

public sealed class ValidateFindingTool
{
    public const string ToolName = "validate_finding";

    public const string Title = "Validate Finding";

    public const string Description =
        "Check findings as draft_changeset would, without drafting: errors, readiness, gaps, xref bindings and " +
        "evidence warnings for each. Take finding files or inline entries. Writes nothing, except one new finding " +
        "file when write is given.";

    public static readonly string InputSchemaJson = SchemaComposer.Compose("""
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "findingPaths": {
              "type": "array",
              "minItems": 1,
              "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
              "description": "Paths to finding files. Give findingPaths, or findings or inputPath, or write, not more than one."
            },
            "write": {
              "type": "object",
              "additionalProperties": false,
              "description": "Write one new finding file: checked as findingPaths would check it, and written only when valid. Give it alone.",
              "properties": {
                "folder": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "An existing folder to write <id>.json into." },
                "site": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "The site the record was found on." },
                "recordKey": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "The record's key on the site; with site it gives the finding its id. Required, except for a dead end." },
                "finding": { "type": "object", "description": "A finding file (describe_schemas finding-file) without draft.id; its meta is written exactly as given." }
              },
              "required": ["folder", "site", "finding"]
            },
            "findings": {
              "type": "array",
              "minItems": 1,
              "description": "Draft entries, the same array draft_changeset takes.",
              "items": {}
            },
            "inputPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "Path to a JSON file holding {\"findings\": [...]}. Give findings or inputPath, not both."
            },
            "requireDraft": {
              "type": "boolean",
              "description": "Report a file with no draft, or with draftGaps, as an error rather than as valid but not ready. Default false."
            }
          }
        }
        """, schema => schema["properties"]!["findings"]!["items"] = JsonNode.Parse(FindingSchemas.FindingJson));

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "success": { "type": "boolean", "description": "true when every finding is valid." },
            "documentChecked": { "type": "boolean", "description": "true when xrefs were resolved against a document; false when only the rules that need no document were checked." },
            "findings": {
              "type": "array",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "file": { "type": ["string", "null"], "description": "The finding file's full path; null for a findings entry." },
                  "id": { "type": ["string", "null"], "description": "draft.id as written." },
                  "valid": { "type": "boolean" },
                  "errors": { "type": "array", "items": { "type": "string" } },
                  "readyToDraft": { "type": "boolean", "description": "true when draft_changeset would compile this finding without error." },
                  "draftGaps": { "type": "array", "items": { "type": "string" } },
                  "bindings": {
                    "type": "array",
                    "items": {
                      "type": "object",
                      "additionalProperties": false,
                      "properties": {
                        "ref": { "type": "string" },
                        "at": { "type": "string", "description": "Where the file names it, e.g. draft.facts[0].record or record.persons[1].xref." },
                        "exists": { "type": "boolean", "description": "Whether the document holds the record; absent for a placeholder or without a document." },
                        "name": { "type": "string", "description": "The person's name, or the source's title." },
                        "lifespan": { "type": "string", "description": "A person's birth-death years, ? for an unknown end." },
                        "declared": { "type": "boolean", "description": "For a placeholder: declared in people, or named as a relation's family." }
                      },
                      "required": ["ref", "at"]
                    }
                  },
                  "schemaVersion": { "type": "string", "description": "The finding-file (or, for an entry, finding) schema version checked against." },
                  "path": { "type": "string", "description": "The finding file write created; absent when nothing was written." },
                  "warnings": {
                    "type": "array",
                    "description": "Evidence warnings for a ready finding, when a document is loaded; they never make it invalid.",
                    "items": {
                      "type": "object",
                      "additionalProperties": false,
                      "properties": {
                        "code": { "type": "string" },
                        "severity": { "type": "string", "enum": ["Warning", "Info"], "description": "As check_plausibility grades it: Info where commentary on the write explains it." },
                        "message": { "type": "string", "description": "check_plausibility's message for the same diagnostic, labelled with the finding's own item." }
                      },
                      "required": ["code", "severity", "message"]
                    }
                  }
                },
                "required": ["file", "id", "valid", "errors", "readyToDraft", "draftGaps", "bindings", "schemaVersion", "warnings"]
              }
            }
          },
          "required": ["success", "documentChecked", "findings"]
        }
        """;

    readonly DocumentSession? _session;
    readonly ToolGate _gate;
    readonly ChangesetPolicy? _policy;
    readonly ToolPaths _paths;

    /// <summary>
    /// A tool bound to <paramref name="session"/> resolves xrefs and uses files only in its GEDCOM's folder, unless
    /// <paramref name="paths"/> says otherwise; with no session it checks shape alone, and <paramref name="paths"/> is required.
    /// </summary>
    public ValidateFindingTool(DocumentSession? session, ToolGate gate, ChangesetPolicy? policy = null, ToolPaths? paths = null)
    {
        _session = session;
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _policy = policy;
        _paths = paths ?? (session is not null
            ? new ToolPaths(session.DocumentPath)
            : throw new ArgumentNullException(nameof(paths), "A tool with no document needs the folder its files are in."));
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.CreatesFiles);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    Task<CallToolResult> InvokeAsync(
        JsonElement? findingPaths = null, JsonElement? findings = null, JsonElement? inputPath = null,
        JsonElement? requireDraft = null, JsonElement? write = null, CancellationToken cancellationToken = default) =>
        HandleAsync(new ValidateFindingArguments(
                findingPaths ?? default, findings ?? default, inputPath ?? default, requireDraft ?? default, write ?? default),
            cancellationToken);

    public Task<CallToolResult> HandleAsync(ValidateFindingArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, ct => ExecuteAsync(arguments, ct), cancellationToken);

    async Task<CallToolResult> ExecuteAsync(ValidateFindingArguments arguments, CancellationToken cancellationToken)
    {
        if (!ToolArguments.TryReadOptionalBool(arguments.RequireDraft, "requireDraft", out bool requireDraft, out string? error))
            return CallToolResults.Error(error!);
        bool hasPaths = !IsAbsent(arguments.FindingPaths);
        bool hasEntries = !IsAbsent(arguments.Findings) || !IsAbsent(arguments.InputPath);
        bool hasWrite = !IsAbsent(arguments.Write);
        if (new[] { hasPaths, hasEntries, hasWrite }.Count(given => given) > 1)
            return CallToolResults.Error("give findingPaths, or findings or inputPath, or write, not more than one.");

        var model = _session is null ? null : (await _session.GetSnapshotAsync(cancellationToken).ConfigureAwait(false)).Model;
        IReadOnlyList<FindingValidation> results;
        if (hasWrite)
        {
            if (!FindingWriteRequest.TryRead(arguments.Write, _paths, out var request, out error)) return CallToolResults.Error(error!);
            return WriteNew(request!, model, requireDraft);
        }
        if (hasPaths)
        {
            if (!ToolArguments.TryReadOptionalStringList(arguments.FindingPaths, "findingPaths", out var names, out error))
                return CallToolResults.Error(error!);
            if (names.Count == 0) return CallToolResults.Error("findingPaths must name at least one finding file.");
            if (!_paths.TryReadAll(names, "findingPaths", out var fullPaths, out error)) return CallToolResults.Error(error!);
            var batch = FindingBatch.Read(fullPaths, _paths);
            var validator = Validator(model, requireDraft, batch.Records);
            results = [.. batch.Files.Select(file => validator.Validate(file, batch.Citable))];
        }
        else
        {
            if (!ArgumentFile.TryResolve(arguments.Findings, "findings", arguments.InputPath, "inputPath", _paths, out var entries, out error))
                return CallToolResults.Error(error!);
            if (entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() == 0)
                return CallToolResults.Error("give findingPaths, findings or inputPath: a non-empty array of finding entries or files.");
            results = Validator(model, requireDraft, new Dictionary<string, JsonElement>()).ValidateEntries(entries);
        }

        return CallToolResults.Success(
            new ValidateFindingResult(results.All(r => r.Valid), model is not null, results), CallToolResults.JsonOptions);
    }

    // The bytes checked are the bytes written, read as findingPaths reads the file they become.
    CallToolResult WriteNew(FindingWriteRequest request, GedModel? model, bool requireDraft)
    {
        if (File.Exists(request.Path))
            return CallToolResults.Error(FindingFileReader.ReadPath(request.Path).ConsumedReason is { } consumed
                ? $"{request.AlreadyWritten} {consumed}"
                : request.AlreadyWritten);
        byte[] bytes = request.Serialize();
        var batch = FindingBatch.Of([FindingFileReader.Read(new MemoryStream(bytes), request.Path)], _paths);
        var validation = Validator(model, requireDraft, batch.Records).Validate(batch.Files[0], batch.Citable);
        if (validation.Valid)
        {
            if (request.TryCreate(bytes) is { } error) return CallToolResults.Error(error);
            validation = validation with { Path = request.Path };
        }
        return CallToolResults.Success(
            new ValidateFindingResult(validation.Valid, model is not null, [validation]), CallToolResults.JsonOptions);
    }

    // The evidence checks need the document itself, so they run only with one.
    FindingValidator Validator(GedModel? model, bool requireDraft, IReadOnlyDictionary<string, JsonElement> records) =>
        new(model, _policy, requireDraft,
            model is null || _session is null ? null : new FindingEvidence(_session.DocumentPath, _policy?.EvidenceOptions ?? EvidenceOptions.None, records));

    static bool IsAbsent(JsonElement element) => element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null;
}

public sealed record ValidateFindingArguments(
    JsonElement FindingPaths, JsonElement Findings, JsonElement InputPath, JsonElement RequireDraft, JsonElement Write = default);

public sealed record ValidateFindingResult(bool Success, bool DocumentChecked, IReadOnlyList<FindingValidation> Findings);
