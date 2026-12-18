using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Matching;
using GedFire.Correlation;
using GedFire.Match;
using GedFire.Schemas;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The draft_correlation MCP tool: runs match_record on each finding's record
// and drafts the correlation edit correlate_finding applies, each entry
// marked draft with the to-dos only the agent can settle. It never decides
// identity, never writes a finding and never touches the GEDCOM; it writes
// only the edit at outPath, so it runs under --read-only.
// ---------------------------------------------------------------------------

public sealed class DraftCorrelationTool
{
    public const string ToolName = "draft_correlation";

    public const string Title = "Draft Correlation";

    public static readonly string Description =
        "Draft the correlation of finding files from match_record, before the agent decides identity. For each finding in " +
        "findingPaths, match_record is run on its record and the result is turned into a draft entry of the correlation edit " +
        "correlate_finding applies (describe_schemas correlation). Binds: each new person in draft.people is linked to its " +
        "record person by record.persons[].placeholder, and is bound to that person's confident match when the verdict is " +
        "single and the xref is not yet bound in the finding, else to the target's matchedKin entry for that record person; " +
        "otherwise a to-do says why not. The focus is the record person match_record names the target for confidently, else " +
        "ranks the target for, the subject first. Argument: the target candidate's anchors unchanged; an exclusion for each " +
        "rival (a ranked candidate other than the target who bears the record's given name or scores at least the " +
        "runner-up's score) by its first contradiction, or by its different given name at the runner-up's score or above; a " +
        "same-given-name rival nothing contradicts is a to-do. With surveyYears, also each same-name survey row of the " +
        "record's given name that a contradiction excludes and that is the match's kin or within surveyYears of the event. " +
        "identity is one sentence from the survey, and verdict match is proposed when a focus exists. To-dos, each " +
        "{code, message}: " + string.Join(", ", TodoCodes.All) + ". These cover a draftGaps entry the draft does not settle, " +
        "a target BIRT or DEAT whose date or place disagrees with the tree, a woman named by her husband's surname on a " +
        "record not of a birth or marriage, two findings (context findings included) giving one record different dates for " +
        "one vital fact, a parent outside studySurnames proposed for drop, and one new person declared under two " +
        "placeholders or spellings across findings, proposed as a rename and name onto the fullest name. A finding that " +
        "already has a verdict, is consumed (apply_changeset wrote its claims to the tree), or is a dead end (a search that found nothing), is skipped and listed. The edit at outPath marks every entry draft: true, so correlate_finding " +
        "refuses it until the agent settles each to-do and removes the marker. Never decides identity and never writes a " +
        "finding or the GEDCOM.";

    public static readonly string InputSchemaJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "findingPaths": { "type": "array", "minItems": 1, "items": { "type": "string", "minLength": 1, "pattern": "\\S" }, "description": "The finding files to draft for." },
            "contextFindingPaths": { "type": "array", "items": { "type": "string", "minLength": 1, "pattern": "\\S" }, "description": "Other open finding files, read only to compare their dates and new people with these; never drafted for." },
            "studySurnames": { "type": "array", "items": { "type": "string", "minLength": 1, "pattern": "\\S" }, "description": "The study's surnames, as select_targets takes them: a father or mother of a subject who bears none, and who bears none either, is proposed for drop." },
            "surveyYears": { "type": "integer", "minimum": 0, "maximum": 200, "description": "A same-name survey row this close to the record's event (yearsFromEvent), or the match's kin, is a close rival to exclude." },
            "maxCandidates": { "type": "integer", "minimum": 1, "maximum": 20, "description": "match_record's candidates per record person, the rivals an exclusion is drafted for. Default 20." },
            "outPath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "Where to write the correlation edit. The folder must exist; refused when it is the GEDCOM file, or exists unless overwrite is true." },
            "overwrite": { "type": "boolean", "description": "Replace an existing file at outPath. Default false." }
          },
          "required": ["findingPaths", "outPath"]
        }
        """;

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "success": { "type": "boolean" },
            "writtenTo": { "type": ["string", "null"], "description": "The full path of the correlation edit written; null when there was nothing to draft or the call failed." },
            "errors": { "type": "array", "items": { "type": "string" } },
            "entries": {
              "type": "array",
              "description": "A digest of each entry written: its proposed verdict (null when match_record ranks the target for no one), bindings and exclusions counted, and to-dos counted by code.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "id": { "type": "string" },
                  "verdict": { "type": ["string", "null"] },
                  "bindings": { "type": "integer" },
                  "exclusions": { "type": "integer" },
                  "todos": { "type": "object", "additionalProperties": { "type": "integer" } }
                },
                "required": ["id", "verdict", "bindings", "exclusions", "todos"]
              }
            },
            "skipped": {
              "type": "array",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": { "finding": { "type": "string" }, "reason": { "type": "string" } },
                "required": ["finding", "reason"]
              }
            },
            "groups": {
              "type": "array",
              "description": "Each new person likely declared under two placeholders or spellings. A member of a context finding (context true) is for the caller to rename; an ambiguous group (one finding declares two members) has no proposal.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "placeholder": { "type": ["string", "null"] },
                  "name": { "type": ["string", "null"] },
                  "ambiguous": { "type": "boolean" },
                  "members": {
                    "type": "array",
                    "items": {
                      "type": "object",
                      "additionalProperties": false,
                      "properties": {
                        "finding": { "type": "string" },
                        "xref": { "type": "string" },
                        "name": { "type": "string" },
                        "sex": { "type": ["string", "null"] },
                        "context": { "type": "boolean" }
                      },
                      "required": ["finding", "xref", "name", "sex", "context"]
                    }
                  }
                },
                "required": ["placeholder", "name", "ambiguous", "members"]
              }
            }
          },
          "required": ["success", "writtenTo", "errors", "entries", "skipped", "groups"]
        }
        """;

    readonly DocumentSession _session;
    readonly ToolPaths _paths;
    readonly ToolGate _gate;
    readonly RecordMatcher _matcher;

    public DraftCorrelationTool(DocumentSession session, ToolGate gate, NicknameDirectory nicknames)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _paths = new ToolPaths(session.DocumentPath);
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        ArgumentNullException.ThrowIfNull(nicknames);
        _matcher = new RecordMatcher(nicknames);
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.CreatesFiles);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    Task<CallToolResult> InvokeAsync(
        JsonElement? findingPaths = null, JsonElement? contextFindingPaths = null, JsonElement? studySurnames = null,
        JsonElement? surveyYears = null, JsonElement? maxCandidates = null, JsonElement? outPath = null, JsonElement? overwrite = null,
        CancellationToken cancellationToken = default) =>
        HandleAsync(new DraftCorrelationArguments(findingPaths ?? default, outPath ?? default)
        {
            ContextFindingPaths = contextFindingPaths ?? default, StudySurnames = studySurnames ?? default,
            SurveyYears = surveyYears ?? default, MaxCandidates = maxCandidates ?? default, Overwrite = overwrite ?? default,
        }, cancellationToken);

    public Task<CallToolResult> HandleAsync(DraftCorrelationArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, ct => ExecuteAsync(arguments, ct), cancellationToken);

    async Task<CallToolResult> ExecuteAsync(DraftCorrelationArguments arguments, CancellationToken cancellationToken)
    {
        if (!TryReadRequest(arguments, out var request, out string? error)) return CallToolResults.Error(error!);

        var snapshot = await _session.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        var findings = ReadFindings(request!.Paths, snapshot, out var skipped, out var errors);
        var context = ReadFindings(request.ContextPaths.Except(request.Paths).ToList(), snapshot, out _, out var contextErrors);
        errors.AddRange(contextErrors);
        if (errors.Count > 0) return Respond(DraftCorrelationResult.Failed(errors));

        var view = new RecordMatchView(request.MaxCandidates);
        var drafter = new CorrelationDrafter(
            record => (RecordMatchResult)view.Present(_matcher.Match(snapshot.MatchIndex, record)),
            new ModelDraftLookup(snapshot.Model), request.Options);
        var draft = drafter.Draft(findings, context);
        if (draft.Entries.Count == 0) return Respond(DraftCorrelationResult.Of(draft, null, skipped));

        var edit = new JsonObject { ["entries"] = new JsonArray([.. draft.Entries.Select(e => (JsonNode)e.ToJson())]) };
        string? written = ChangesetFileWriter.TryWrite(request.Out.FullPath, FindingFileWriter.Serialize(edit), request.Out.Replace, out error);
        if (written is null) return Respond(DraftCorrelationResult.Failed([error!]));
        return Respond(DraftCorrelationResult.Of(draft, written, skipped));
    }

    static CallToolResult Respond(DraftCorrelationResult result) => CallToolResults.Success(result, CallToolResults.JsonOptions);

    sealed record Request(IReadOnlyList<string> Paths, IReadOnlyList<string> ContextPaths, int MaxCandidates, CorrelationDraftOptions Options, ReportRequest Out);

    bool TryReadRequest(DraftCorrelationArguments arguments, out Request? request, out string? error)
    {
        request = null;
        if (!ToolArguments.TryReadOptionalStringList(arguments.FindingPaths, "findingPaths", out var paths, out error)) return false;
        if (paths.Count == 0)
        {
            error = "findingPaths is required: the finding files to draft for.";
            return false;
        }
        if (!ToolArguments.TryReadOptionalStringList(arguments.ContextFindingPaths, "contextFindingPaths", out var context, out error)) return false;
        if (!ToolArguments.TryReadOptionalStringList(arguments.StudySurnames, "studySurnames", out var surnames, out error)) return false;
        if (!ToolArguments.TryReadOptionalInt(arguments.SurveyYears, "surveyYears", 0, 200, -1, out int years, out error)) return false;
        if (!ToolArguments.TryReadOptionalInt(arguments.MaxCandidates, "maxCandidates", 1, RecordMatchView.MaxCandidatesLimit,
                RecordMatchView.MaxCandidatesLimit, out int max, out error)) return false;
        if (!ReportFile.TryRead(arguments.OutPath, arguments.Overwrite, default, _paths, out var output, out error, "outPath")) return false;
        if (output is null)
        {
            error = "outPath is required: where to write the correlation edit.";
            return false;
        }
        if (!_paths.TryReadAll(paths, "findingPaths", out var fullPaths, out error)) return false;
        if (!_paths.TryReadAll(context, "contextFindingPaths", out var fullContext, out error)) return false;

        var options = new CorrelationDraftOptions(surnames.Count > 0 ? new StudySurnames(surnames) : null, years >= 0 ? years : null);
        request = new Request(Distinct(fullPaths), Distinct(fullContext), max, options, output);
        return true;
    }

    static List<string> Distinct(IEnumerable<string> paths) => [.. paths.Distinct(StringComparer.OrdinalIgnoreCase)];

    // Each file must be a valid finding file whose record persons are people in the document.
    static List<CorrelationFinding> ReadFindings(
        IReadOnlyList<string> paths, DocumentSnapshot snapshot, out List<SkippedFinding> skipped, out List<string> errors)
    {
        var findings = new List<CorrelationFinding>();
        skipped = [];
        errors = [];
        foreach (string path in paths)
        {
            var file = FindingFileReader.ReadPath(path);
            errors.AddRange(file.Errors);
            errors.AddRange(new FindingBinder(snapshot.Model).Record(file.Record)
                .Where(b => b.Exists == false).Select(b => $"{path}: {b.At} {b.Ref} is not a person in the document."));
            if (!file.IsValid) continue;
            if (CorrelationFinding.From(file, out string? reason) is { } finding) findings.Add(finding);
            else skipped.Add(new SkippedFinding(file.Id ?? Path.GetFileNameWithoutExtension(path), reason!));
        }
        return findings;
    }
}

public sealed record DraftCorrelationArguments(JsonElement FindingPaths, JsonElement OutPath)
{
    public JsonElement ContextFindingPaths { get; init; }
    public JsonElement StudySurnames { get; init; }
    public JsonElement SurveyYears { get; init; }
    public JsonElement MaxCandidates { get; init; }
    public JsonElement Overwrite { get; init; }
}

/// <summary>A finding draft_correlation drafts nothing for, with the reason.</summary>
public sealed record SkippedFinding(string Finding, string Reason);

/// <summary>One entry written, in brief: its verdict, bindings and exclusions counted, and its to-dos counted by code.</summary>
public sealed record DraftCorrelationDigest(string Id, string? Verdict, int Bindings, int Exclusions, IReadOnlyDictionary<string, int> Todos);

public sealed record DraftCorrelationResult(
    bool Success, string? WrittenTo, IReadOnlyList<string> Errors, IReadOnlyList<DraftCorrelationDigest> Entries,
    IReadOnlyList<SkippedFinding> Skipped, IReadOnlyList<NewPersonGroup> Groups)
{
    public static DraftCorrelationResult Failed(IReadOnlyList<string> errors) => new(false, null, errors, [], [], []);

    public static DraftCorrelationResult Of(CorrelationDraft draft, string? writtenTo, IReadOnlyList<SkippedFinding> skipped) =>
        new(true, writtenTo, [],
            [.. draft.Entries.Select(e => new DraftCorrelationDigest(e.Id, e.Verdict, e.Bind.Count, e.Exclusions,
                e.Todos.GroupBy(t => t.Code).ToDictionary(g => g.Key, g => g.Count())))],
            skipped, draft.Groups);
}
