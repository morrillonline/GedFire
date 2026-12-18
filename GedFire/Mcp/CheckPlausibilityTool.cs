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
        "Dry-run a proposal changeset against this server's bound GEDCOM document (the same in-memory path " +
        "validate_changeset uses) and return just the plausibility findings the changeset would newly " +
        "introduce -- a chronological or biological implausibility (e.g. a parent's age at a child's birth, " +
        "an event recorded out of canonical order, a possible duplicate person, an ancestor cycle) that the " +
        "combination of the changeset's new facts and the target's existing facts creates, or a replacement " +
        "that loses specificity (GEN201: a date or place replaced with a less specific form of the value the " +
        "file holds -- a warning only, never a block). Structured " +
        "{code, severity, message, xref} records, for a caller that wants to route on severity directly " +
        "rather than parsing validate_changeset's log lines. Writes nothing. Always requires a changeset -- " +
        "there is no whole-document plausibility sweep. A new parent, spouse or child the person it attaches to already " +
        "has (a parent in that role, or a spouse or child of an agreeing name) fails the run with an error naming that " +
        "relative, unless the op lists it in notDuplicateOf. Pass after, a list of {changesetPath, items}, to check this " +
        "changeset against the document as it will stand once those earlier changesets are applied, in order, in memory; " +
        "nothing is written, and an earlier changeset that does not apply fails the run with its own errors. " +
        "It also runs the evidence checks a reviewer would otherwise make by hand (GEN5xx, GEN6xx): a birth graded above QUAY 1 " +
        "from a later record (GEN511), a value or link only QUAY 0 supports (GEN521), a date, place or name no cited text states " +
        "(GEN531-GEN533), a replaced value or a conflicting finding without commentary (GEN541, GEN542), weaker evidence replacing " +
        "stronger (GEN551), a death place borrowed from a burial or residence (GEN561), a derived date (GEN571-GEN573), a duplicate or " +
        "record-specific new source (GEN581-GEN583), note years and order (GEN591-GEN593), and structural slips (GEN601-GEN606). " +
        "Pass findingPaths, the finding files the changeset was drafted from, so each citation is compared with the extracts and " +
        "records of the findings it names (citation.findings); without them the checks read only the citations' pages and extracts " +
        "(GEN500). None of these blocks a changeset: each is a Warning, or Info where commentary on the write explains it, in which " +
        "case the reviewer judges the commentary. GEN201 and, for a wife the changeset creates, GEN405 are graded the same way.";

    public static readonly string InputSchemaJson = SchemaComposer.Compose(ChangesetToolSchemas.InputSchemaWithAfterJson, schema =>
        schema["properties"]!["findingPaths"] = JsonNode.Parse("""
            {
              "type": "array",
              "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
              "description": "The finding files (gedfire schema finding-file) the changeset was drafted from: the findingPaths of its draft_changeset call. Each is read and checked as draft_changeset reads it, and each citation is compared with the extract and record of the findings its findings names. A finding a citation names that no file holds is GEN501. Omit to check only the citations' own pages and extracts (GEN500)."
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
              "description": "Whether the dry run completed. false means errors explains why (e.g. an op failed validation, or a new Error-severity finding -- GEN302 ancestor cycle, or a conformance regression -- would block the changeset); diagnostics may still be empty in that case."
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
                  "severity": { "type": "string", "enum": ["Info", "Warning", "Error"], "description": "Error only for GEN302 (ancestor cycle) and GEN401 (invalid name characters). Info for GEN406 (given name Baby or Child), GEN500 (evidence checks limited), GEN405 for a wife the tree already holds, and any evidence check that commentary on the write explains. Every other code is Warning." },
                  "message": { "type": "string" },
                  "xref": { "type": ["string", "null"], "description": "The INDI or FAM xref the finding is anchored to." }
                },
                "required": ["code", "severity", "message", "xref"]
              },
              "description": "Plausibility findings this changeset would newly introduce -- pre-existing findings the file already carried are never included -- and the evidence checks' findings on its writes. Empty when there are none, or when success is false because validation failed before any diagnostics could be computed."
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
        if (!ChangesetRequest.TryLoad(fullChangeset, items, out var request, out var error))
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
