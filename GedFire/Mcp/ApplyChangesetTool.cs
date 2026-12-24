using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Policy;
using GedFire.Schemas;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The apply_changeset MCP tool: one of the two tools on this server that write
// the bound document (import_gedcom is the other). Runs the identical validation validate_changeset does,
// then -- unless the server was started with --read-only -- applies and
// verifies exactly as `gedfire apply` does, through GedCore.Apply directly.
// A successful write is picked up by DocumentSession's own staleness check
// on the next tool call; this class never touches DocumentSession itself.
// See ChangesetToolSupport for the execution path shared with
// validate_changeset.
// ---------------------------------------------------------------------------

public sealed class ApplyChangesetTool
{
    public const string ToolName = "apply_changeset";

    public const string Title = "Apply Changeset";

    public const string Description =
        "Apply a proposal changeset to this server's bound GEDCOM document: validate the selected ops, apply them to a " +
        "copy, verify the result and only then write the file. validate_changeset previews the same arguments. Refused " +
        "under --read-only, on a policy violation or on a contract error. reportPath writes the full result to a file " +
        "and returns a digest unless verbose. findingPaths marks the drafted findings consumed, which closes them to " +
        "correlate_finding and draft_changeset; findingsMarked lists them. plan applies several approved changesets in " +
        "order with one write: any failure stops it with nothing written. earned adds the cards the apply earns.";

    public static readonly string InputSchemaJson = SchemaComposer.Compose(ChangesetToolSchemas.InputSchemaWithEarnedJson, schema =>
    {
        schema.AsObject().Remove("required");
        schema["description"] = "Give changesetPath and items, or plan.";
        schema["properties"]!["findingPaths"] = JsonNode.Parse(ConsumedFindings.SchemaJson);
        schema["properties"]!["plan"] = JsonNode.Parse(ChangesetPlan.SchemaJson);
    });

    public static readonly string OutputSchemaJson = SchemaComposer.Compose(ChangesetToolSchemas.OutputSchemaJson, schema =>
        schema["properties"]!["plan"] = JsonNode.Parse("""
            {
              "type": "array",
              "description": "With plan, on success: each entry's result, in order.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "changesetPath": { "type": "string" },
                  "result": { "type": "object", "description": "The entry's result in the shape a single apply returns: the full result, or its digest when its reportPath was written and verbose is false." }
                },
                "required": ["changesetPath", "result"]
              }
            }
            """));

    readonly string _absoluteGedcomPath;
    readonly ToolPaths _paths;
    readonly ToolGate _gate;
    readonly bool _readOnly;
    readonly ChangesetPolicy? _policy;
    readonly TimeProvider _clock;

    public ApplyChangesetTool(
        string absoluteGedcomPath, ToolGate gate, bool readOnly, ChangesetPolicy? policy = null, TimeProvider? clock = null)
    {
        _policy = policy;
        if (string.IsNullOrEmpty(absoluteGedcomPath)) throw new ArgumentException("Path must not be empty.", nameof(absoluteGedcomPath));
        _absoluteGedcomPath = absoluteGedcomPath;
        _paths = new ToolPaths(absoluteGedcomPath);
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _readOnly = readOnly;
        _clock = clock ?? TimeProvider.System;
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.Writes);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    // The delegate McpServerTool.Create binds arguments to and invokes.
    Task<CallToolResult> InvokeAsync(
        string? changesetPath = null, string? items = null, JsonElement? reportPath = null, JsonElement? overwrite = null,
        JsonElement? verbose = null, JsonElement? findingPaths = null, JsonElement? plan = null, JsonElement? earned = null,
        JsonElement? studySurnames = null, JsonElement? scopeXrefs = null, CancellationToken cancellationToken = default)
        => HandleAsync(
            new ApplyChangesetArguments(changesetPath, items)
            {
                ReportPath = reportPath ?? default, Overwrite = overwrite ?? default, Verbose = verbose ?? default,
                FindingPaths = findingPaths ?? default, Plan = plan ?? default,
                Earned = earned ?? default, StudySurnames = studySurnames ?? default, ScopeXrefs = scopeXrefs ?? default,
            },
            cancellationToken);

    /// <summary>
    /// The tool's actual behavior, reachable directly without any MCP
    /// protocol machinery: admission through ToolGate, then the work itself.
    /// Never throws: every failure -- including the --read-only refusal --
    /// becomes an isError CallToolResult, the same last-chance-handler
    /// pattern as the other document tools.
    /// </summary>
    public Task<CallToolResult> HandleAsync(string changesetPath, string items, CancellationToken cancellationToken) =>
        HandleAsync(new ApplyChangesetArguments(changesetPath, items), cancellationToken);

    public Task<CallToolResult> HandleAsync(
        string changesetPath, string items, JsonElement reportPath, JsonElement overwrite, CancellationToken cancellationToken) =>
        HandleAsync(new ApplyChangesetArguments(changesetPath, items) { ReportPath = reportPath, Overwrite = overwrite }, cancellationToken);

    public Task<CallToolResult> HandleAsync(
        string changesetPath, string items, JsonElement reportPath, JsonElement overwrite, JsonElement verbose,
        CancellationToken cancellationToken) =>
        HandleAsync(
            new ApplyChangesetArguments(changesetPath, items) { ReportPath = reportPath, Overwrite = overwrite, Verbose = verbose },
            cancellationToken);

    public Task<CallToolResult> HandleAsync(ApplyChangesetArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, ct => Task.FromResult(Execute(arguments, ct)), cancellationToken);

    CallToolResult Execute(ApplyChangesetArguments arguments, CancellationToken cancellationToken)
    {
        if (_readOnly)
            return CallToolResults.Error(
                "This server was started with --read-only: apply_changeset is disabled. Restart `gedfire mcp` " +
                "without --read-only to enable it, or use validate_changeset to preview the same changeset.");

        bool single = arguments.ChangesetPath is not null || arguments.Items is not null;
        bool planned = arguments.Plan.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);
        if (single == planned)
            return CallToolResults.Error("give changesetPath and items, or plan, not both.");
        if (!EarnedArgument.TryRead(arguments.Earned, arguments.StudySurnames, arguments.ScopeXrefs, cardsGiven: null, out var earned, out _, out string? error))
            return CallToolResults.Error(error!);
        return planned ? ApplyPlan(arguments, earned, cancellationToken) : ApplyOne(arguments, earned, cancellationToken);
    }

    CallToolResult ApplyPlan(ApplyChangesetArguments arguments, EarnedRequest? earned, CancellationToken cancellationToken)
    {
        if (arguments.FindingPaths.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null)
            || arguments.ReportPath.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
            return CallToolResults.Error("with plan, give each entry its own reportPath and findingPaths.");
        if (!ChangesetPlan.TryRead(arguments.Plan, arguments.Overwrite, arguments.Verbose, _paths, out var plan, out string? error))
            return CallToolResults.Error(error!);
        return plan!.Apply(_absoluteGedcomPath, _policy, Today(), cancellationToken, earned);
    }

    CallToolResult ApplyOne(ApplyChangesetArguments arguments, EarnedRequest? earned, CancellationToken cancellationToken)
    {
        if (arguments.ChangesetPath is not { } changesetPath || arguments.Items is not { } items)
            return CallToolResults.Error("changesetPath and items are both required, unless plan is given.");
        if (!_paths.TryRead(changesetPath, "changesetPath", out string fullChangeset, out string? error))
            return CallToolResults.Error(error!);
        if (!ReportFile.TryRead(arguments.ReportPath, arguments.Overwrite, arguments.Verbose, _paths, out var report, out error))
            return CallToolResults.Error(error!);
        if (!TryReadFindings(arguments, changesetPath, fullChangeset, out var findings, out error))
            return CallToolResults.Error(error!);

        return ChangesetToolSupport.Execute(
            _absoluteGedcomPath, fullChangeset, items, dryRun: false, cancellationToken, _policy, report: report,
            applied: findings is null ? null : result => findings.MarkAfter(result, Today()), earned: earned);
    }

    // The finding files are checked against the changeset's findings table before anything is applied.
    bool TryReadFindings(
        ApplyChangesetArguments arguments, string changesetPath, string fullChangeset, out ConsumedFindings? findings, out string? error)
    {
        findings = null;
        error = null;
        if (arguments.FindingPaths.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return true;
        if (!ChangesetFile.TryRead(fullChangeset, out var file, out error)) return false;
        string? reportPath = arguments.ReportPath.ValueKind == JsonValueKind.String ? arguments.ReportPath.GetString() : null;
        return ConsumedFindings.TryRead(arguments.FindingPaths, "findingPaths", _paths, changesetPath, file!.Json, reportPath, out findings, out error);
    }

    DateOnly Today() => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
}

/// <summary>apply_changeset's arguments: one changeset by changesetPath and items, or a plan of several.</summary>
public sealed record ApplyChangesetArguments(string? ChangesetPath, string? Items)
{
    public JsonElement ReportPath { get; init; }
    public JsonElement Overwrite { get; init; }
    public JsonElement Verbose { get; init; }
    public JsonElement FindingPaths { get; init; }
    public JsonElement Plan { get; init; }
    public JsonElement Earned { get; init; }
    public JsonElement StudySurnames { get; init; }
    public JsonElement ScopeXrefs { get; init; }
}
