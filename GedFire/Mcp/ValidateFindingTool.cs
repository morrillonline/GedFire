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
        "Check findings the way draft_changeset takes them, without drafting: finding files by findingPaths " +
        "(the finding-file schema: draft, argument, verdict, draftGaps, record, consumed and the caller's meta; any other top-level key, or " +
        "a draft.id that differs from the file name, is refused; consumed must be an array of {on, changeset, report}, which only apply_changeset writes), or draft entries by findings or inputPath. Per finding " +
        "it returns valid and errors (by field path), readyToDraft, draftGaps, and bindings: each xref the draft or a " +
        "record person names, with exists, name and lifespan for a document record or declared for a @New...@ " +
        "placeholder. Every rule the finding alone decides is checked with or without a document, and even while " +
        "draftGaps keep it from drafting: field shapes, GEDCOM 7 dates, fact tags, QUAY ceilings, placeholder " +
        "declarations, sex on a new partner or parent, verbatim excerpts, one grade per quoted text, and that a finding " +
        "holds no notes (a biography's notes are draft_changeset note entries). A fact's or relation's cites[].finding is resolved against the other findings checked with it and " +
        "against the file <id>.json beside the citing file; the cited finding may aim at any target, is not drafted, and " +
        "its excerpt must be in that finding's extract. While draftGaps " +
        "are open, a new person no relation links yet and a finding with nothing to compile are not errors, only not " +
        "ready; once the gaps close they are errors. A finding with purpose \"biography\" has something to compile without facts or " +
        "relations: a biography note entry will cite it, which draft_changeset checks and validate_finding, given no notes, does not. Against the " +
        "server's document a finding that is ready is also compiled, citing the findings its facts and relations cite, by draft_changeset's own checks, so the " +
        "errors are the ones draft_changeset gives for the same fault and readyToDraft is true exactly when " +
        "draft_changeset compiles that file without error; each record person's xref must name a person. A file with no " +
        "draft or with draftGaps is not ready, and is an error only with requireDraft. Against a document, each finding that is " +
        "ready also carries warnings: the evidence checks check_plausibility would report on the changeset compiled from that " +
        "finding alone that need only its own draft and record (GEN511 a birth graded above QUAY 1 from a later record, GEN521 " +
        "QUAY 0 alone, GEN531-GEN533 a date, place or name no cited text states, GEN571-GEN573 a derived date), with the same " +
        "codes, severities and commentary clearance, the findings it cites supplied (with findings or inputPath, only the other " +
        "entries, which carry no record). A finding not ready gets none. Warnings never make a finding invalid. Writes nothing, " +
        "unless given write: {folder, site, recordKey, finding}, which writes one new finding file. finding is a finding file " +
        "without draft.id; its id is \"F-\" and the first 12 hex digits of sha1(site + \"|\" + recordKey), and it is checked as " +
        "findingPaths would check <folder>/<id>.json, then written there only when valid (open draftGaps do not stop it). " +
        "An existing file of that id refuses the call, and a finding that carries consumed is refused: only apply_changeset writes it. meta is written exactly as given. The result gives the finding's id " +
        "and the path written. A dead end (draft.purpose \"dead-end\") records a search that found nothing: its draft holds " +
        "exactly id, purpose, target (xref, card), source (name, class, information, locator, accessed), extract (the results " +
        "page's own words) and search {query, filters, hits, coverage {place, from, to}, spellings}; facts, relations, people, " +
        "existingPeople and notes are refused, even empty, as are verdict, argument, draftGaps and record beside it. A valid dead " +
        "end is valid but never readyToDraft. Its write takes no recordKey: the key is \"dead-end|\" + source.name + \"|\" + query " +
        "+ \"|\" + the filters sorted and joined by \";\", each part trimmed, its runs of spaces made one and lower-cased, so the " +
        "same search written again is refused. Any other finding may carry search, the search that found its record, in the same " +
        "shape with hits at least 1; it is checked as on a dead end and does not change the finding's id.";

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
                "recordKey": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "The record's key on that site. draft.id is \"F-\" and the first 12 hex digits of sha1(site + \"|\" + recordKey). Required, except for a dead end (draft.purpose \"dead-end\"), whose key GedFire computes from its search and which refuses one." },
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
                    "description": "Evidence checks check_plausibility runs that this finding's own draft and record decide (GEN511, GEN521, GEN531-GEN533, GEN571-GEN573), run on the finding alone: only with a document and only when readyToDraft; otherwise empty. Never make the finding invalid.",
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
