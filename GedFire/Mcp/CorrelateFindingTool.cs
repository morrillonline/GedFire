using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using GedCore.Correlation;
using GedCore.Policy;
using GedCore.Validate.Evidence;
using GedFire.Schemas;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The correlate_finding MCP tool: applies a correlation edit to finding files
// once the agent has decided identity, checks every edited finding as
// validate_finding does against the document, and writes them all or none.
// It writes finding files, never the GEDCOM, so it runs under --read-only;
// the caller's meta is written back byte-for-byte.
// ---------------------------------------------------------------------------

public sealed class CorrelateFindingTool
{
    public const string ToolName = "correlate_finding";

    public const string Title = "Correlate Finding";

    public static readonly string Description =
        "Apply a correlation edit (describe_schemas correlation) to finding files once identity is decided: one entry per " +
        "finding, matched to a file in findingPaths by its id (<id>.json). The edit is checked strictly first: an unknown " +
        "key, a malformed value, or an entry still marked draft: true refuses the whole call, listing every fault by path, " +
        "before any finding is read. A match sets the finding's verdict and argument and edits its draft in this order: " +
        "source (class, information, locator, accessed, name, author, publication, ref), extract, search (the search that found the record, set in " +
        "place of any the finding holds; it needs reason), " +
        "factEdits (by draft.facts index as read; null removes a field), facts, target, bind (the placeholder becomes the " +
        "tree xref everywhere in the draft; a bound person no relation names joins existingPeople), rename, drop (the " +
        "person's declaration, facts and relations, and a new family left with no relation, with its facts), people, " +
        "relations, notDuplicateOf, then the gaps. An added fact or relation the draft holds is not added twice; a relation " +
        "for a held link adds its new cites and replaces its commentary. Gaps: each draftGaps entry naming a placeholder " +
        "the edit bound, dropped or linked by a relation is closed; settleGaps close and openGaps open; a record person " +
        "whose placeholder was bound takes the tree xref; and the gaps the tree decides are recomputed: a citeOnly fact the " +
        "tree does not hold at its date and place (naming the tree's more specific date when it holds one), and a QUAY 0 " +
        "fact (a lead) that states more than the tree holds, or any QUAY 0 fact on a placeholder. An unmatched entry sets " +
        "verdict unmatched and removes the argument; draft_changeset then drafts nothing from it. An edit naming a " +
        "placeholder, index or gap the finding does not hold is a fault, and a finding that already has a verdict is " +
        "refused unless force is true; on such a finding a placeholder or gap an earlier run removed counts as applied, so " +
        "the same edit applied again writes the same files, except that factEdits with a drop are refused, as the drop " +
        "may have moved the indexes, and a fact removed by a null factEdits entry is removed by its index, so such an edit is not applied twice. The same entry corrects a finding after review, with force: a factEdits entry also " +
        "sets a fact's quay, class, information, excerpt, date, place, value and record, and null in place of its changes removes the " +
        "fact (refused with a drop on a finding already correlated); relationEdits (by draft.relations index as read) sets a relation's quay; " +
        "factEdits and relationEdits set commentary, and their cites ({\"<j>\": {commentary}}) set a cite's commentary, null removing it; source corrects draft.source; " +
        "extractEdits [{replace, with}] replace a misread or unread span (replace must occur in the extract exactly once; needs reason) " +
        "and the result gives the extract before and after; " +
        "extract corrects the extract only by adding text (it must hold every part of the old one, the runs between " +
        "ellipses, word for word); and an entry that gives no argument keeps the one the finding holds, changed part by " +
        "part by argumentEdits: anchors and exclusions replaced by their index as read (null removes one, so such an edit " +
        "is not applied twice), addAnchors and addExclusions, identity, cautions and difficulty. reason, on any entry, is " +
        "returned with its finding for the caller's log and never written. locked lists the ids of findings whose claims " +
        "are already in the tree: each is the record of what was applied, so an entry for one refuses the call, as does an entry for a consumed finding (one apply_changeset marked consumed; the error names its id and first changeset) or for a dead end (a search that found nothing, never correlated). " +
        "Every edited finding is then checked as validate_finding checks it against the " +
        "document, with the findings it cites, and with the server's policy file each commentary the edit writes is held " +
        "to its banned phrases: a finding validate_finding reports valid: false refuses the call and nothing is written; " +
        "one it reports valid is written, whatever its warnings. Findings are written all or none; meta stays " +
        "byte-for-byte as it was. The result gives each finding's verdict, open gaps, warnings (as validate_finding " +
        "returns them), notes (its Info warnings) and reason, and a check for each match whose argument.cautions is non-empty while " +
        "its draft carries no commentary. dryRun runs every check and writes nothing. Pass reportPath to write the full " +
        "result to a file; the response then leaves out the per-finding list unless verbose is true.";

    public static readonly string InputSchemaJson = SchemaComposer.Compose("""
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "findingPaths": { "type": "array", "minItems": 1, "items": { "type": "string", "minLength": 1, "pattern": "\\S" }, "description": "The finding files the edit may change, each <id>.json; a file no entry names is left alone." },
            "edits": { "description": "The correlation edit, {\"entries\": [...]}. Give edits or editsPath, not both." },
            "editsPath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "A file holding the correlation edit, such as the one draft_correlation wrote." },
            "force": { "type": "boolean", "description": "Correlate a finding that already has a verdict again, as a correction after review does. Default false." },
            "locked": { "type": "array", "items": { "type": "string", "minLength": 1, "pattern": "\\S" }, "description": "The ids of findings whose claims are already in the tree. GedFire never reads meta, so the caller names them; an entry for one refuses the call and nothing is written." },
            "dryRun": { "type": "boolean", "description": "Run every check and report the result, writing nothing. Default false." },
            "reportPath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "Write the full result to this file; the response then leaves out the per-finding list unless verbose is true. The folder must exist; refused when it is the GEDCOM file, or exists unless overwrite is true." },
            "overwrite": { "type": "boolean", "description": "Replace an existing file at reportPath. Default false." },
            "verbose": { "type": "boolean", "description": "With reportPath, return the full result as well. Default false." }
          },
          "required": ["findingPaths"]
        }
        """, schema => schema["properties"]!["edits"] = CorrelationSchemas.Correlation());

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "success": { "type": "boolean" },
            "dryRun": { "type": "boolean" },
            "written": { "type": "boolean", "description": "True when the edited findings were written." },
            "errors": { "type": "array", "items": { "type": "string" }, "description": "Every fault that refused the call: in the edit by path, in a finding by its id." },
            "counts": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "findings": { "type": "integer" }, "matched": { "type": "integer" }, "unmatched": { "type": "integer" },
                "openGaps": { "type": "integer" }, "notes": { "type": "integer" }, "checks": { "type": "integer" }
              },
              "required": ["findings", "matched", "unmatched", "openGaps", "notes", "checks"]
            },
            "checks": { "type": "array", "items": { "type": "string" }, "description": "A match whose argument.cautions is non-empty while its draft carries no commentary: the family page would print a disputed value with no word about the other reading." },
            "findings": {
              "type": "array",
              "description": "Absent when reportPath was given without verbose.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "id": { "type": "string" },
                  "file": { "type": "string" },
                  "verdict": { "type": "string", "enum": ["match", "unmatched"] },
                  "openGaps": { "type": "array", "items": { "type": "string" } },
                  "warnings": {
                    "type": "array",
                    "description": "The warnings validate_finding gives the edited finding, as it returns them. None refuses the call.",
                    "items": {
                      "type": "object",
                      "additionalProperties": false,
                      "properties": {
                        "code": { "type": "string" },
                        "severity": { "type": "string", "enum": ["Warning", "Info"] },
                        "message": { "type": "string" }
                      },
                      "required": ["code", "severity", "message"]
                    }
                  },
                  "notes": { "type": "array", "items": { "type": "string" }, "description": "The Info-severity warnings, each as its code and message." },
                  "reason": { "type": "string", "description": "The entry's reason, for the caller's log; absent when the entry gave none." },
                  "extract": {
                    "type": "object",
                    "additionalProperties": false,
                    "description": "The extract before and after the edit; present only when the edit changed it.",
                    "properties": { "before": { "type": ["string", "null"] }, "after": { "type": ["string", "null"] } },
                    "required": ["before", "after"]
                  }
                },
                "required": ["id", "file", "verdict", "openGaps", "warnings", "notes"]
              }
            },
            "reportWrittenTo": { "type": ["string", "null"] }
          },
          "required": ["success", "dryRun", "written", "errors", "counts", "checks", "reportWrittenTo"]
        }
        """;

    readonly DocumentSession _session;
    readonly ToolPaths _paths;
    readonly ToolGate _gate;
    readonly ChangesetPolicy? _policy;

    public CorrelateFindingTool(DocumentSession session, ToolGate gate, ChangesetPolicy? policy = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _paths = new ToolPaths(session.DocumentPath);
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _policy = policy;
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.EditsFiles);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    Task<CallToolResult> InvokeAsync(
        JsonElement? findingPaths = null, JsonElement? edits = null, JsonElement? editsPath = null, JsonElement? force = null,
        JsonElement? dryRun = null, JsonElement? reportPath = null, JsonElement? overwrite = null, JsonElement? verbose = null,
        JsonElement? locked = null, CancellationToken cancellationToken = default) =>
        HandleAsync(new CorrelateFindingArguments(findingPaths ?? default)
        {
            Edits = edits ?? default, EditsPath = editsPath ?? default, Force = force ?? default, DryRun = dryRun ?? default,
            ReportPath = reportPath ?? default, Overwrite = overwrite ?? default, Verbose = verbose ?? default, Locked = locked ?? default,
        }, cancellationToken);

    public Task<CallToolResult> HandleAsync(CorrelateFindingArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, ct => ExecuteAsync(arguments, ct), cancellationToken);

    async Task<CallToolResult> ExecuteAsync(CorrelateFindingArguments arguments, CancellationToken cancellationToken)
    {
        if (!TryReadRequest(arguments, out var request, out string? error)) return CallToolResults.Error(error!);

        var (entries, editErrors) = CorrelationEditReader.Read(request!.Edits);
        if (editErrors.Count > 0) return Respond(request, Refused(request, editErrors));
        var lockedFaults = LockedFaults(entries, request.Locked);
        if (lockedFaults.Count > 0) return Respond(request, Refused(request, lockedFaults));

        var files = ReadFindings(request.Paths, entries, request.Force, out var faults);
        if (faults.Count > 0) return Respond(request, Refused(request, faults));

        var snapshot = await _session.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        var lookup = new ModelDraftLookup(snapshot.Model);
        var editor = new FindingEditor(lookup, lookup);
        var extracts = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (entry, file) in entries.Select(e => (e, files[e.Id])))
        {
            extracts[entry.Id] = Extract(file.Content);
            faults.AddRange(editor.Apply(file.Content, entry).Faults);
            faults.AddRange(BannedProse(entry));
        }
        if (faults.Count > 0) return Respond(request, Refused(request, faults));

        var checkedFiles = Check(entries, files, extracts, snapshot, out faults);
        if (faults.Count > 0) return Respond(request, Refused(request, faults));

        bool written = false;
        if (!request.DryRun)
        {
            if (FindingFileWriter.ReplaceAll([.. checkedFiles.Select(c => (c.Text.Path, c.Bytes))]) is { } writeError)
                return Respond(request, Refused(request, [writeError]));
            written = true;
        }
        return Respond(request, CorrelateFindingResult.Of(request.DryRun, written, checkedFiles.Select(c => c.Outcome).ToList()));
    }

    sealed record Request(IReadOnlyList<string> Paths, JsonElement Edits, bool Force, bool DryRun, ReportRequest? Report)
    {
        public IReadOnlySet<string> Locked { get; init; } = new HashSet<string>();
    }

    // A finding whose claims are in the tree is the record of what was applied.
    static List<string> LockedFaults(IReadOnlyList<CorrelationEntry> entries, IReadOnlySet<string> locked) =>
        [.. entries.Where(e => locked.Contains(e.Id))
            .Select(e => $"{e.Id}: the finding is locked: its claims are in the tree, so it is the record of what was applied and is not rewritten.")];

    bool TryReadRequest(CorrelateFindingArguments arguments, out Request? request, out string? error)
    {
        request = null;
        if (!ToolArguments.TryReadOptionalStringList(arguments.FindingPaths, "findingPaths", out var paths, out error)) return false;
        if (paths.Count == 0)
        {
            error = "findingPaths is required: the finding files the edit may change.";
            return false;
        }
        if (!ToolArguments.TryReadOptionalBool(arguments.Force, "force", out bool force, out error)) return false;
        if (!ToolArguments.TryReadOptionalBool(arguments.DryRun, "dryRun", out bool dryRun, out error)) return false;
        if (!ToolArguments.TryReadOptionalStringList(arguments.Locked, "locked", out var locked, out error)) return false;
        if (!ReportFile.TryRead(arguments.ReportPath, arguments.Overwrite, arguments.Verbose, _paths, out var report, out error)) return false;
        if (!TryReadEdits(arguments.Edits, arguments.EditsPath, out var edits, out error)) return false;
        if (!_paths.TryWriteAll(paths, "findingPaths", out var fullPaths, out error)) return false;

        request = new Request(fullPaths, edits, force, dryRun, report)
        {
            Locked = locked.Select(id => id.Trim()).ToHashSet(StringComparer.Ordinal),
        };
        return true;
    }

    // editsPath holds the edit itself, so the file draft_correlation wrote is passed unchanged.
    bool TryReadEdits(JsonElement inline, JsonElement pathElement, out JsonElement edits, out string? error)
    {
        edits = inline;
        if (!ToolArguments.TryReadOptionalString(pathElement, "editsPath", out string? path, out error)) return false;
        bool given = inline.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);
        if (path is null)
        {
            error = given ? null : "give edits or editsPath: the correlation edit to apply.";
            return given;
        }
        if (given)
        {
            error = "give edits or editsPath, not both.";
            return false;
        }
        if (!_paths.TryRead(path, "editsPath", out string full, out error)) return false;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(full));
            edits = document.RootElement.Clone();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            error = $"editsPath {full} could not be read: {ex.Message}";
            return false;
        }
    }

    // Each entry's file, by id; a file no entry names is left alone.
    static Dictionary<string, FindingFileText> ReadFindings(
        IReadOnlyList<string> paths, IReadOnlyList<CorrelationEntry> entries, bool force, out List<string> faults)
    {
        faults = [];
        var byId = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var named in paths.Distinct(StringComparer.OrdinalIgnoreCase).GroupBy(Path.GetFileNameWithoutExtension))
        {
            if (named.Count() > 1) faults.Add($"findingPaths names more than one file for {named.Key}: {string.Join(", ", named)}.");
            byId[named.Key!] = named.First();
        }

        var files = new Dictionary<string, FindingFileText>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (!byId.TryGetValue(entry.Id, out string? path))
            {
                faults.Add($"{entry.Id}: findingPaths holds no {entry.Id}.json.");
                continue;
            }
            var read = FindingFileReader.ReadPath(path);
            if (!read.IsValid)
            {
                faults.AddRange(read.Errors.Select(e => $"{entry.Id}: {e}"));
                continue;
            }
            if (read.IsDeadEnd)
                faults.Add($"{entry.Id}: a dead end, a search that found nothing, is never correlated.");
            else if (read.ConsumedReason is { } consumed)
                faults.Add($"{entry.Id}: {consumed}");
            else if (read.Verdict is { } verdict && !force)
                faults.Add($"{entry.Id}: already correlated (verdict {verdict}); pass force: true to correlate it again.");
            else files[entry.Id] = FindingFileText.Read(path);
        }
        return files;
    }

    IEnumerable<string> BannedProse(CorrelationEntry entry) =>
        _policy is null ? []
        : entry.Commentaries(entry.Id).SelectMany(c => _policy.BannedProseIn(c.Text).Select(v => $"{c.Path} {v}."));

    sealed record CheckedFile(FindingFileText Text, byte[] Bytes, CorrelatedFinding Outcome);

    static string? Extract(JsonObject file) => DraftXrefs.Text(file["draft"]?["extract"]);

    // Every edited finding as validate_finding checks it: only an error refuses, so a finding keeps the warnings it had.
    List<CheckedFile> Check(
        IReadOnlyList<CorrelationEntry> entries, Dictionary<string, FindingFileText> texts, IReadOnlyDictionary<string, string?> extracts,
        DocumentSnapshot snapshot, out List<string> faults)
    {
        faults = [];
        var edited = entries.Select(e => texts[e.Id]).ToList();
        var bytes = edited.Select(f => f.Serialize()).ToList();
        var files = edited.Select((f, i) => FindingFileReader.Read(new MemoryStream(bytes[i]), f.Path)).ToList();
        var batch = FindingBatch.Of(files, _paths);
        var validator = new FindingValidator(snapshot.Model, _policy, requireDraft: false,
            new FindingEvidence(_session.DocumentPath, _policy?.EvidenceOptions ?? EvidenceOptions.None, batch.Records));

        var result = new List<CheckedFile>();
        for (int i = 0; i < edited.Count; i++)
        {
            var validation = validator.Validate(files[i], batch.Citable);
            string id = Path.GetFileNameWithoutExtension(edited[i].Path);
            faults.AddRange(validation.Errors.Select(e => $"{id}: {e}"));
            string? before = extracts[entries[i].Id], after = Extract(edited[i].Content);
            var outcome = new CorrelatedFinding(id, edited[i].Path, files[i].Verdict!, files[i].Gaps, validation.Warnings)
            {
                Check = SilentCaution(edited[i].Content, id),
                Reason = entries[i].Reason,
                Extract = before == after ? null : new ExtractChange(before, after),
            };
            result.Add(new CheckedFile(edited[i], bytes[i], outcome));
        }
        return result;
    }

    // A disputed value printed with no word about the other reading.
    static string? SilentCaution(JsonObject file, string id) =>
        DraftXrefs.Text(file["verdict"]) == CorrelationEntry.Match
        && DraftXrefs.Text(file["argument"]?["cautions"]) is { Length: > 0 } cautions
        && file["draft"] is JsonObject draft && !DraftXrefs.HasCommentary(draft)
            ? $"{id}: argument.cautions weighs a conflict (\"{cautions}\") but the draft carries no commentary; say which reading is preferred and why in the commentary of the fact or cite it concerns."
            : null;

    static CorrelateFindingResult Refused(Request request, IReadOnlyList<string> errors) => CorrelateFindingResult.Failed(request.DryRun, errors);

    static CallToolResult Respond(Request request, CorrelateFindingResult result)
    {
        if (request.Report is not { } report) return CallToolResults.Success(result, CallToolResults.JsonOptions);
        var full = result with { ReportWrittenTo = report.FullPath };
        if (!ReportFile.TryWrite(full, report, out string? error))
            return CallToolResults.Success(result with { Errors = [.. result.Errors, $"report not written: {error}"] }, CallToolResults.JsonOptions);
        return CallToolResults.Success(report.Verbose ? full : full with { Findings = null }, CallToolResults.JsonOptions);
    }
}

public sealed record CorrelateFindingArguments(JsonElement FindingPaths)
{
    public JsonElement Edits { get; init; }
    public JsonElement EditsPath { get; init; }
    public JsonElement Force { get; init; }
    public JsonElement DryRun { get; init; }
    public JsonElement ReportPath { get; init; }
    public JsonElement Overwrite { get; init; }
    public JsonElement Verbose { get; init; }
    public JsonElement Locked { get; init; }
}

/// <summary>One edited finding: its verdict, the gaps still open, the warnings validate_finding gives it, and the entry's reason.</summary>
public sealed record CorrelatedFinding(string Id, string File, string Verdict, IReadOnlyList<string> OpenGaps, IReadOnlyList<FindingWarning> Warnings)
{
    /// <summary>The Info warnings, each as its code and message.</summary>
    public IReadOnlyList<string> Notes { get; } = [.. Warnings.Where(w => w.Severity != "Warning").Select(w => $"{w.Code} {w.Message}")];

    [JsonIgnore] public string? Check { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Reason { get; init; }

    /// <summary>The extract before and after the edit, when the edit changed it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ExtractChange? Extract { get; init; }
}

/// <summary>A finding's extract as it was and as the edit left it.</summary>
public sealed record ExtractChange(string? Before, string? After);

public sealed record CorrelateFindingCounts(int Findings, int Matched, int Unmatched, int OpenGaps, int Notes, int Checks);

public sealed record CorrelateFindingResult(
    bool Success, bool DryRun, bool Written, IReadOnlyList<string> Errors, CorrelateFindingCounts Counts, IReadOnlyList<string> Checks)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<CorrelatedFinding>? Findings { get; init; }

    public string? ReportWrittenTo { get; init; }

    public static CorrelateFindingResult Failed(bool dryRun, IReadOnlyList<string> errors) =>
        new(false, dryRun, false, errors, new CorrelateFindingCounts(0, 0, 0, 0, 0, 0), []);

    public static CorrelateFindingResult Of(bool dryRun, bool written, IReadOnlyList<CorrelatedFinding> findings)
    {
        var checks = findings.Select(f => f.Check).OfType<string>().ToList();
        var counts = new CorrelateFindingCounts(
            findings.Count, findings.Count(f => f.Verdict == CorrelationEntry.Match), findings.Count(f => f.Verdict == CorrelationEntry.Unmatched),
            findings.Sum(f => f.OpenGaps.Count), findings.Sum(f => f.Notes.Count), checks.Count);
        return new(true, dryRun, written, [], counts, checks) { Findings = findings };
    }
}
