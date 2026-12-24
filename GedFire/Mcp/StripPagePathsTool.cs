using System.Text.Json;
using System.Text.Json.Serialization;
using GedCore;
using GedCore.Cleanup;
using GedCore.Policy;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The strip_page_paths MCP tool: drafts the cleanup that removes the text the
// server's policy bans (bannedPatterns, such as a local cache path) from
// citation pages, as a changeset of deleteCitationPagePart ops, with a report
// of every page it rewrites or leaves alone. Writes the changeset (and the
// report) to new files; never touches the GEDCOM, so it stays available
// under --read-only.
// ---------------------------------------------------------------------------

public sealed class StripPagePathsTool
{
    public const string ToolName = "strip_page_paths";

    public const string Title = "Strip Page Paths";

    public const string Description =
        "Draft a changeset that removes local file paths banned by the server's policy from citation pages, keeping " +
        "the rest of each citation, and report what was left and why. Needs a policy file with bannedPatterns.";

    public const string InputSchemaJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "outPath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "Where to write the changeset. Refused when it is this server's GEDCOM file, or exists unless overwrite is true." },
            "reportPath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "Write the full result to this file and leave the report out of the response. The folder must exist; an existing file needs overwrite." },
            "overwrite": { "type": "boolean", "description": "Replace an existing file at outPath or reportPath. Default false." }
          },
          "required": ["outPath"]
        }
        """;

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "changesetWrittenTo": { "type": "string", "description": "The full path of the changeset written." },
            "reportWrittenTo": { "type": ["string", "null"], "description": "The full path the result was also written to when reportPath was given, else null." },
            "items": { "type": "integer", "description": "The changeset's items: one per record with a page rewritten." },
            "rewritten": { "type": "integer", "description": "How many citation pages the changeset rewrites." },
            "leftAlone": { "type": "object", "additionalProperties": { "type": "integer" }, "description": "The pages with banned text left in the tree, counted by reason." },
            "report": {
              "type": "object",
              "description": "Pages rewritten and left alone, with reasons and totals; absent with reportPath.",
              "properties": {
                "rewritten": { "type": "array", "items": { "type": "object" } },
                "leftAlone": { "type": "array", "items": { "type": "object" } },
                "totals": { "type": "object" }
              }
            }
          },
          "required": ["changesetWrittenTo", "reportWrittenTo", "items", "rewritten", "leftAlone"]
        }
        """;

    readonly string _absoluteGedcomPath;
    readonly ToolPaths _paths;
    readonly ToolGate _gate;
    readonly ChangesetPolicy? _policy;

    public StripPagePathsTool(string absoluteGedcomPath, ToolGate gate, ChangesetPolicy? policy)
    {
        if (string.IsNullOrEmpty(absoluteGedcomPath)) throw new ArgumentException("Path must not be empty.", nameof(absoluteGedcomPath));
        _absoluteGedcomPath = absoluteGedcomPath;
        _paths = new ToolPaths(absoluteGedcomPath);
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _policy = policy;
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.CreatesFiles);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    Task<CallToolResult> InvokeAsync(
        JsonElement? outPath = null, JsonElement? reportPath = null, JsonElement? overwrite = null,
        CancellationToken cancellationToken = default)
        => HandleAsync(new StripPagePathsArguments(outPath ?? default, reportPath ?? default, overwrite ?? default), cancellationToken);

    public Task<CallToolResult> HandleAsync(StripPagePathsArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, _ => Task.FromResult(Execute(arguments)), cancellationToken);

    CallToolResult Execute(StripPagePathsArguments arguments)
    {
        if (_policy is not { BannedExpressions.Count: > 0 })
            return CallToolResults.Error(
                "strip_page_paths removes what the policy bans: start the server with --policy naming a file that has bannedPatterns.");
        if (!CleanupFiles.TryRead(arguments.OutPath, arguments.ReportPath, arguments.Overwrite, _paths, out var files, out string? error))
            return CallToolResults.Error(error!);

        var drafted = PagePathStripper.Draft(GedReader.ReadFile(_absoluteGedcomPath), _policy.BannedExpressions);
        return files!.Write(drafted.Changeset, (written, reportWrittenTo, withReport) => new StripPagePathsResult(
            written, reportWrittenTo, drafted.Changeset["items"]!.AsArray().Count, drafted.Report.Totals.Rewritten,
            drafted.Report.Totals.LeftAlone)
        {
            Report = withReport ? drafted.Report : null,
        });
    }
}

public sealed record StripPagePathsArguments(JsonElement OutPath, JsonElement ReportPath = default, JsonElement Overwrite = default);

public sealed record StripPagePathsResult(
    string ChangesetWrittenTo, string? ReportWrittenTo, int Items, int Rewritten, IReadOnlyDictionary<string, int> LeftAlone)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PageStripReport? Report { get; init; }
}
