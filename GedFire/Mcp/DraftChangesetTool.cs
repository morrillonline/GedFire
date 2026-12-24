using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using GedCore.Drafting;
using GedCore.Policy;
using GedCore.Validate.Evidence;
using GedFire.Schemas;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The draft_changeset MCP tool: compiles findings into a changeset in the op
// dialect so the mechanical parts (source reuse, one citation per source, page
// and grade, verbatim locators, QUAY ceilings) are written the same way every
// time. The author supplies the judgement: each fact's value and grade, and
// any note wording. Never touches the GEDCOM file; validate_changeset and
// apply_changeset remain the only tools that read or write a changeset's effect.
// ---------------------------------------------------------------------------

public sealed class DraftChangesetTool
{
    public const string ToolName = "draft_changeset";

    public const string Title = "Draft Changeset";

    public const string Description =
        "Compile research findings, biography notes and media into a changeset for review. You supply the judgement " +
        "(facts, dates, grades, note text); it places them in the tree, reuses sources and builds the ops, refusing " +
        "unsupported grades, name mismatches and likely duplicate people. Returns the changeset, decisions (some left" +
        " open) and errors. outPath or outFolder writes changeset files; the GEDCOM is not changed. Run " +
        "validate_changeset next, or pass check.";

    public static readonly string InputSchemaJson = SchemaComposer.Compose("""
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "findings": {
              "type": "array",
              "minItems": 1,
              "description": "The findings to compile; required unless inputPath, findingPaths, notes, notesPath, media or mediaPath is given. Unrecognized fields are rejected.",
              "items": {}
            },
            "inputPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "A file holding {\"findings\": [...]}, in place of findings."
            },
            "findingPaths": {
              "type": "array",
              "minItems": 1,
              "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
              "description": "Finding files (describe_schemas finding-file) compiled as one set, from each file's draft and argument. Unready or unmatched files are skipped; consumed ones refused."
                          },
                          "notes": {
                            "type": "array",
                            "description": "Biography notes and withdrawals, in order. Give notes or notesPath.",
                            "items": {}
                          },
                          "notesPath": {
                            "type": "string",
                            "minLength": 1,
                            "pattern": "\\S",
                            "description": "A file holding {\"notes\": [...]}, in place of notes."
            },
            "media": {
              "type": "array",
              "description": "Media objects to create or update, link and mark as portraits. Give media or mediaPath.",
              "items": {}
            },
            "mediaPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "Path to a JSON file holding {\"media\": [...]}, the same array as media. Give media or mediaPath, not both."
            },
            "outPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "Changeset file to write. An existing file needs overwrite. Give outPath or outFolder."
            },
            "reportPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "Write the full result to this file and return a digest (verbose: true for both). The folder must exist; an existing file needs overwrite."
            },
            "overwrite": {
              "type": "boolean",
              "description": "Replace an existing file at outPath or reportPath, or in outFolder. Default false."
            },
            "verbose": {
              "type": "boolean",
              "description": "Return the full result too; with outFolder, list every decision."
            }
          }
        }
        """, schema =>
        {
            schema["properties"]!["findings"]!["items"] = JsonNode.Parse(FindingSchemas.FindingJson);
            schema["properties"]!["notes"]!["items"] = JsonNode.Parse(FindingSchemas.NoteEntryJson);
            schema["properties"]!["media"]!["items"] = JsonNode.Parse(FindingSchemas.MediaEntryJson);
            DraftChangesetSchemas.AddInputs(schema);
        });

    public static readonly string OutputSchemaJson = SchemaComposer.Compose("""
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "description": "The full result, or -- when reportPath was given without verbose -- a digest, with the full result in the report file.",
          "properties": {
            "success": { "type": "boolean", "description": "False on any error, including a failed check." },
            "changeset": { "type": ["object", "null"], "description": "The changeset; null on failure or with outFolder. Not in the digest." },
            "decisions": {
              "type": "array",
              "description": "With outFolder: decisions belonging to no one changeset. Not in the digest.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "kind": { "type": "string", "enum": ["reused-source", "minted-source", "minted-person", "merged-citation", "kept-citation", "dropped-seed", "resolved", "open", "also-prints", "dead-end"] },
                  "detail": { "type": "string" },
                  "findings": { "type": "array", "items": { "type": "string" } }
                },
                "required": ["kind", "detail", "findings"]
              }
            },
            "items": {
              "type": "array",
              "description": "Digest only: one entry per drafted item -- its number, its target, and how many ops it carries.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "item": { "type": "integer" },
                  "target": { "type": "string" },
                  "ops": { "type": "integer" }
                },
                "required": ["item", "target", "ops"]
              }
            },
            "decisionsSummary": { "type": "string", "description": "Digest only: the decisions counted by kind; the report file holds each one." },
            "errors": { "type": "array", "items": { "type": "string" } },
            "writtenTo": { "type": ["string", "null"], "description": "The full path outPath wrote, or null; with outFolder each changeset names its own path." },
            "reportWrittenTo": { "type": ["string", "null"], "description": "The full path the result was also written to when reportPath was given, else null." }
          },
          "required": ["success", "errors", "writtenTo", "reportWrittenTo"]
        }
        """, DraftChangesetSchemas.AddOutputs);

    readonly DocumentSession _session;
    readonly ToolPaths _paths;
    readonly ToolGate _gate;
    readonly ChangesetPolicy? _policy;

    public DraftChangesetTool(DocumentSession session, ToolGate gate, ChangesetPolicy? policy = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _paths = new ToolPaths(session.DocumentPath);
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _policy = policy;
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.CreatesFiles);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    // Arguments arrive as raw JsonElements so a wrong shape is reported by
    // field name rather than failing inside the SDK binder.
    Task<CallToolResult> InvokeAsync(
        JsonElement? findings = null, JsonElement? inputPath = null, JsonElement? findingPaths = null,
        JsonElement? outPath = null, JsonElement? overwrite = null, JsonElement? reportPath = null,
        JsonElement? verbose = null, JsonElement? notes = null, JsonElement? notesPath = null,
        JsonElement? media = null, JsonElement? mediaPath = null, JsonElement? outFolder = null, JsonElement? outPrefix = null,
        JsonElement? check = null, JsonElement? cards = null, JsonElement? cardsPath = null, JsonElement? studySurnames = null,
        CancellationToken cancellationToken = default)
        => HandleAsync(
            new DraftChangesetArguments(
                findings ?? default, inputPath ?? default, findingPaths ?? default, outPath ?? default, overwrite ?? default,
                reportPath ?? default, verbose ?? default, notes ?? default, notesPath ?? default, media ?? default, mediaPath ?? default)
            {
                OutFolder = outFolder ?? default, OutPrefix = outPrefix ?? default, Check = check ?? default,
                Cards = cards ?? default, CardsPath = cardsPath ?? default, StudySurnames = studySurnames ?? default,
            },
            cancellationToken);

    public Task<CallToolResult> HandleAsync(JsonElement findings, JsonElement outPath, JsonElement overwrite, CancellationToken cancellationToken) =>
        HandleAsync(new DraftChangesetArguments(findings, default, default, outPath, overwrite), cancellationToken);

    public Task<CallToolResult> HandleAsync(
        JsonElement findings, JsonElement inputPath, JsonElement outPath, JsonElement overwrite, CancellationToken cancellationToken) =>
        HandleAsync(new DraftChangesetArguments(findings, inputPath, default, outPath, overwrite), cancellationToken);

    public Task<CallToolResult> HandleAsync(DraftChangesetArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, ct => ExecuteAsync(arguments, ct), cancellationToken);

    async Task<CallToolResult> ExecuteAsync(DraftChangesetArguments arguments, CancellationToken cancellationToken)
    {
        if (!ToolArguments.TryReadOptionalString(arguments.OutPath, "outPath", out string? path, out string? error))
            return CallToolResults.Error(error!);
        if (!ToolArguments.TryReadOptionalBool(arguments.Overwrite, "overwrite", out bool replace, out error))
            return CallToolResults.Error(error!);
        string? outPath = null;
        if (path is not null && !_paths.TryWrite(path, "outPath", out outPath, out error))
            return CallToolResults.Error(error!);
        if (!ReportFile.TryRead(arguments.ReportPath, arguments.Overwrite, arguments.Verbose, _paths, out var report, out error))
            return CallToolResults.Error(error!);
        if (report is not null && outPath is not null && outPath == report.FullPath)
            return CallToolResults.Error("reportPath must differ from outPath.");
        if (!DraftFolder.TryRead(arguments, replace, _paths, out var folder, out error))
            return CallToolResults.Error(error!);
        if (!DraftCheckRequest.TryRead(arguments, _paths, out var check, out error))
            return CallToolResults.Error(error!);
        if (!ToolArguments.TryReadOptionalBool(arguments.Verbose, "verbose", out bool verbose, out error))
            return CallToolResults.Error(error!);

        if (folder is not null)
        {
            var (perPerson, refused) = await new PersonChangesetDrafter(_session, _policy, _paths).DraftAsync(arguments, folder, check, cancellationToken).ConfigureAwait(false);
            return perPerson is null ? CallToolResults.Error(refused!) : RespondPerPerson(perPerson, report, verbose);
        }

        var input = DraftInputReader.ReadFindings(arguments, _paths, out error);
        if (error is not null) return CallToolResults.Error(error);
        var notes = DraftInputReader.ReadNotes(arguments, _paths, input.Findings.Concat(input.Cited).Select(f => f.Id), out error);
        if (error is not null) return CallToolResults.Error(error);
        if (!ArgumentFile.TryResolve(arguments.Media, "media", arguments.MediaPath, "mediaPath", _paths, out var mediaElement, out error))
            return CallToolResults.Error(error!);
        var media = DraftFindingReader.ReadMedia(mediaElement);
        var inputErrors = input.Errors.Concat(notes.Errors).Concat(media.Errors).ToList();
        if (inputErrors.Count > 0)
            return Respond(new DraftChangesetResult(false, null, [], inputErrors, null), report);

        var snapshot = await _session.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        var draft = new ChangesetDrafter(new ModelDraftLookup(snapshot.Model), _policy)
            .Draft(input.Findings, [.. input.Cited, .. notes.Cited], notes.Notes, media.Media);
        if (input.Files.Count > 0) draft = draft with { Errors = FindingFileLoader.NameFiles(draft.Errors, input.Files) };

        byte[]? bytes = draft.Success ? ChangesetFileWriter.Serialize(draft.Changeset!) : null;
        string? writtenTo = null;
        if (outPath is not null && bytes is not null)
        {
            writtenTo = ChangesetFileWriter.TryWrite(outPath, bytes, replace, out string? writeError);
            if (writeError is not null) return Respond(new DraftChangesetResult(false, draft.Changeset, draft.Decisions, [writeError], null), report);
        }

        var result = new DraftChangesetResult(draft.Success, draft.Changeset, draft.Decisions, draft.Errors, writtenTo);
        if (bytes is null || (writtenTo is null && check is null)) return Respond(result, report);

        var digest = check is null ? null : new ChangesetCheck(_session.DocumentPath, _policy)
            .Run(Encoding.UTF8.GetString(bytes), check, Evidence(input, notes), cancellationToken);
        var targets = input.Findings.Select(f => f.Target.Xref).Distinct(StringComparer.Ordinal).ToList();
        var group = new PersonGroup(targets.Count == 1 ? targets[0] : "", input.Findings, notes.Notes);
        var described = DraftedChangesets.Describe(1, group, draft, bytes, writtenTo, input.Origins, digest).Quiet() with
        {
            // A changeset drafted to one file may serve several people; it names its person only when it has one.
            Target = targets.Count == 1 ? targets[0] : null,
        };
        return Respond(result with { Success = described.Success, Changesets = [described] }, report);
    }

    // The findings drafted and cited, each with its record when its file holds one.
    List<EvidenceFinding> Evidence(FindingInput input, NoteInput notes)
    {
        var records = FindingBatch.Of(input.Read, _paths).Records;
        return [.. input.Findings.Concat(input.Cited).Concat(notes.Cited).DistinctBy(f => f.Id)
            .Select(f => new EvidenceFinding(f.Id, f.Extract, records.TryGetValue(f.Id, out var record) ? FindingRecord.Read(record) : null))];
    }

    // The result is also written to the report file when one was asked for. The report never changes the outcome: a write
    // that fails leaves reportWrittenTo null and says so in an open decision. A written report quiets the response to a
    // digest of the result, unless verbose asks for both.
    static CallToolResult Respond(DraftChangesetResult result, ReportRequest? report)
    {
        if (report is null) return CallToolResults.Success(result, CallToolResults.JsonOptions);

        var reported = result with { ReportWrittenTo = report.FullPath };
        if (!ReportFile.TryWrite(reported, report, out string? error))
            return CallToolResults.Success(result with { Decisions = [.. result.Decisions, NotReported(error)] }, CallToolResults.JsonOptions);
        return CallToolResults.Success(
            report.Verbose ? reported : DraftChangesetDigest.Of(reported), CallToolResults.JsonOptions);
    }

    // One changeset per person: the report file holds every decision of each; the response lists only the open ones,
    // unless verbose asks for all.
    static CallToolResult RespondPerPerson(DraftChangesetResult result, ReportRequest? report, bool verbose)
    {
        if (report is not null)
        {
            var reported = result with { ReportWrittenTo = report.FullPath };
            if (ReportFile.TryWrite(reported, report, out string? error)) result = reported;
            else result = result with { Decisions = [.. result.Decisions, NotReported(error)] };
        }
        return CallToolResults.Success(
            verbose ? result : result with { Changesets = [.. result.Changesets!.Select(c => c.Quiet())] }, CallToolResults.JsonOptions);
    }

    static DraftDecision NotReported(string? error) => new(DraftDecisionKinds.Open, $"report not written: {error}", []);
}

public sealed record DraftChangesetArguments(
    JsonElement Findings, JsonElement InputPath, JsonElement FindingPaths, JsonElement OutPath, JsonElement Overwrite,
    JsonElement ReportPath = default, JsonElement Verbose = default, JsonElement Notes = default, JsonElement NotesPath = default,
    JsonElement Media = default, JsonElement MediaPath = default)
{
    public JsonElement OutFolder { get; init; }
    public JsonElement OutPrefix { get; init; }
    public JsonElement Check { get; init; }
    public JsonElement Cards { get; init; }
    public JsonElement CardsPath { get; init; }
    public JsonElement StudySurnames { get; init; }
}

public sealed record DraftChangesetResult(
    bool Success, JsonObject? Changeset, IReadOnlyList<DraftDecision> Decisions, IReadOnlyList<string> Errors, string? WrittenTo)
{
    /// <summary>The path the result was also written to when reportPath was given.</summary>
    public string? ReportWrittenTo { get; init; }

    /// <summary>Each changeset written or checked: one per person with outFolder, else the one drafted; absent when there is none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<DraftedChangeset>? Changesets { get; init; }

    /// <summary>With outFolder: what to write each owed biography from.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<BiographyBrief>? Briefs { get; init; }
}
