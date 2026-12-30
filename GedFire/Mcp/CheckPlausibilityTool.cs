using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Apply;
using GedCore.Policy;
using GedCore.Validate.Evidence;
using GedFire.Schemas;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The check_plausibility MCP tool: dry-runs a proposal changeset (the same
// in-memory path validate_changeset uses) and returns just the *new*
// PlausibilityChecker findings the changeset would introduce, structured as
// {code, severity, message, xref} instead of the "conformance note:" log
// lines validate_changeset/apply_changeset already carry, plus the evidence
// checks that compare each write with the text and records it cites. Writes
// nothing. Like its siblings, it always requires a changeset: there is no
// whole-document mode.
// ---------------------------------------------------------------------------

public sealed class CheckPlausibilityTool
{
    public const string ToolName = "check_plausibility";

    public const string Title = "Check Plausibility";

    public const string Description =
        "Dry-run a changeset and return the plausibility problems it would newly introduce (impossible ages or dates," +
        " possible duplicates, loss of detail) and weaknesses in its evidence, as {code, severity, message, xref}. " +
        "Call it when reviewing a changeset. Writes nothing.";

    public static readonly string InputSchemaJson = SchemaComposer.Compose(ChangesetToolSchemas.InputSchemaWithAfterJson, schema =>
        schema["properties"]!["findingPaths"] = JsonNode.Parse("""
            {
              "type": "array",
              "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
              "description": "The finding files the changeset was drafted from, so citations are compared with their extracts and records. Without them only pages and extracts are checked (GEN500)."
            }
            """));

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "success": {
              "type": "boolean",
              "description": "False when errors explains why the dry run could not complete."
            },
            "log": {
              "type": "array",
              "items": { "type": "string" },
              "description": "Human-readable trace of what was checked, in order -- the same lines validate_changeset produces."
            },
            "errors": {
              "type": "array",
              "items": { "type": "string" },
              "description": "Validation failures. Non-empty only when success is false."
            },
            "diagnostics": {
              "type": "array",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "code": { "type": "string", "description": "Stable rule code, e.g. \"GEN102\"." },
                  "severity": { "type": "string", "enum": ["Info", "Warning", "Error"], "description": "Error for GEN302 and GEN401; Info for GEN406, GEN500, GEN405 on a held wife and checks commentary explains; else Warning." },
                  "message": { "type": "string" },
                  "xref": { "type": ["string", "null"], "description": "The INDI or FAM xref the finding is anchored to." }
                },
                "required": ["code", "severity", "message", "xref"]
              },
              "description": "Plausibility findings the changeset newly introduces."
            }
          },
          "required": ["success", "log", "errors", "diagnostics"]
        }
        """;

    readonly string _absoluteGedcomPath;
    readonly ToolGate _gate;
    readonly EvidenceOptions _options;
    readonly ToolPaths _paths;

    public CheckPlausibilityTool(string absoluteGedcomPath, ToolGate gate, ChangesetPolicy? policy = null)
    {
        if (string.IsNullOrEmpty(absoluteGedcomPath)) throw new ArgumentException("Path must not be empty.", nameof(absoluteGedcomPath));
        _absoluteGedcomPath = absoluteGedcomPath;
        _paths = new ToolPaths(absoluteGedcomPath);
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _options = policy?.EvidenceOptions ?? EvidenceOptions.None;
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    // The delegate McpServerTool.Create binds arguments to and invokes.
    Task<CallToolResult> InvokeAsync(
        string changesetPath, string items, JsonElement? after = null, JsonElement? findingPaths = null, CancellationToken cancellationToken = default)
        => HandleAsync(changesetPath, items, after ?? default, findingPaths ?? default, cancellationToken);

    /// <summary>
    /// The tool's actual behavior, reachable directly without any MCP
    /// protocol machinery: admission through ToolGate, then the work itself.
    /// Never throws: every failure becomes an isError CallToolResult, the
    /// same last-chance-handler pattern as the other document tools.
    /// </summary>
    public Task<CallToolResult> HandleAsync(string changesetPath, string items, CancellationToken cancellationToken) =>
        HandleAsync(changesetPath, items, default, cancellationToken);

    /// <param name="after">Changesets, as {changesetPath, items} entries, applied in memory first; default for none.</param>
    public Task<CallToolResult> HandleAsync(string changesetPath, string items, JsonElement after, CancellationToken cancellationToken) =>
        HandleAsync(changesetPath, items, after, default, cancellationToken);

    /// <param name="findingPaths">The finding files the changeset was drafted from; default for none.</param>
    public Task<CallToolResult> HandleAsync(
        string changesetPath, string items, JsonElement after, JsonElement findingPaths, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate,
                ct => Task.FromResult(Execute(changesetPath, items, after, findingPaths, ct)),
                cancellationToken);

    CallToolResult Execute(string changesetPath, string items, JsonElement after, JsonElement findingPaths, CancellationToken cancellationToken)
    {
        if (!_paths.TryRead(changesetPath, "changesetPath", out string fullChangeset, out string? pathError))
            return CallToolResults.Error(pathError!);
        if (!ChangesetRequest.TryLoad(fullChangeset, _paths.GedcomPath!, items, out var request, out var error))
            return error!;
        if (!PriorChangesets.TryRead(after, _paths, out var prior, out string? afterError))
            return CallToolResults.Error(afterError!);
        if (!EvidenceFindingFiles.TryLoad(findingPaths, _paths, out var findings, out string? findingsError))
            return CallToolResults.Error(findingsError!);

        ApplyResult result;
        try
        {
            result = prior.DryRun(_absoluteGedcomPath, request!, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return CallToolResults.Error($"Could not open '{_absoluteGedcomPath}': {ex.Message}");
        }

        return CallToolResults.Success(
            new CheckPlausibilityResult(result.Success, result.Log, result.Errors, Diagnostics(result, request!, findings, _options)),
            CallToolResults.JsonOptions);
    }

    /// <summary>The findings a dry run of <paramref name="request"/> newly introduces, and the evidence checks' findings on its writes.</summary>
    internal static List<PlausibilityFinding> Diagnostics(
        ApplyResult run, ChangesetRequest request, IReadOnlyList<EvidenceFinding>? findings, EvidenceOptions options) =>
        [.. EvidenceChecker.Check(new EvidenceRequest(run, request.Changeset, request.Json, request.ItemNumbers) { Findings = findings, Options = options })
            .Select(d => new PlausibilityFinding(d.Code, d.Severity.ToString(), d.Message, d.Xref))];
}
