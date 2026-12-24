using System.Text.Json;
using System.Text.Json.Serialization;
using GedCore;
using GedCore.Cleanup;
using GedFire.Gen;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The strip_finding_quotations MCP tool: drafts the one-time cleanup that
// removes the quoted text findings put into the tree's citations, as a
// changeset of deleteCitationText ops, with a report of every quoted citation
// it strips or leaves alone. Writes the changeset (and the report) to new
// files; never touches the GEDCOM, so it stays available under --read-only.
// ---------------------------------------------------------------------------

public sealed class StripFindingQuotationsTool
{
    public const string ToolName = "strip_finding_quotations";

    public const string Title = "Strip Finding Quotations";

    public static readonly string Description =
        "Draft a changeset that removes text quoted from findings out of the tree's citations, keeping source, page, " +
        "grade and commentary, and report what was left and why. Writes only outPath and reportPath.";

    public const string InputSchemaJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "findingsDir": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "The folder of finding files (gedfire schema finding-file), read with its subfolders." },
            "outPath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "Where to write the changeset. Refused when it is this server's GEDCOM file, or exists unless overwrite is true." },
            "reportPath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "Write the full result to this file and leave the report out of the response. The folder must exist; an existing file needs overwrite." },
            "minLength": { "type": "integer", "minimum": 0, "description": "Leave alone a quoted text shorter than this many characters. Default 0." },
            "overwrite": { "type": "boolean", "description": "Replace an existing file at outPath or reportPath. Default false." }
          },
          "required": ["findingsDir", "outPath"]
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
            "items": { "type": "integer", "description": "The changeset's items: one per record that loses a quotation." },
            "stripped": { "type": "integer", "description": "How many quoted texts the changeset removes." },
            "characters": { "type": "integer", "description": "How many characters of quoted text it removes in all." },
            "leftAlone": { "type": "object", "additionalProperties": { "type": "integer" }, "description": "The quoted texts left in the tree, counted by reason." },
            "findingFiles": { "type": "integer", "description": "How many finding files under findingsDir had a readable draft." },
            "unreadFindingFiles": { "type": "array", "items": { "type": "string" }, "description": "Why each other .json file under findingsDir was not read." },
            "report": {
              "type": "object",
              "description": "Citations stripped and left alone, with reasons and totals; absent with reportPath.",
              "properties": {
                "stripped": { "type": "array", "items": { "type": "object" } },
                "leftAlone": { "type": "array", "items": { "type": "object" } },
                "totals": { "type": "object" }
              }
            }
          },
          "required": ["changesetWrittenTo", "reportWrittenTo", "items", "stripped", "characters", "leftAlone", "findingFiles", "unreadFindingFiles"]
        }
        """;

    readonly string _absoluteGedcomPath;
    readonly ToolPaths _paths;
    readonly ToolGate _gate;

    public StripFindingQuotationsTool(string absoluteGedcomPath, ToolGate gate)
    {
        if (string.IsNullOrEmpty(absoluteGedcomPath)) throw new ArgumentException("Path must not be empty.", nameof(absoluteGedcomPath));
        _absoluteGedcomPath = absoluteGedcomPath;
        _paths = new ToolPaths(absoluteGedcomPath);
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.CreatesFiles);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    Task<CallToolResult> InvokeAsync(
        JsonElement? findingsDir = null, JsonElement? outPath = null, JsonElement? reportPath = null,
        JsonElement? minLength = null, JsonElement? overwrite = null, CancellationToken cancellationToken = default)
        => HandleAsync(
            new StripFindingQuotationsArguments(
                findingsDir ?? default, outPath ?? default, reportPath ?? default, minLength ?? default, overwrite ?? default),
            cancellationToken);

    public Task<CallToolResult> HandleAsync(StripFindingQuotationsArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, _ => Task.FromResult(Execute(arguments)), cancellationToken);

    CallToolResult Execute(StripFindingQuotationsArguments arguments)
    {
        if (!TryReadRequest(arguments, out var request, out string? error)) return CallToolResults.Error(error!);

        var folder = FindingFolderReader.Read(request!.FindingsDir, _paths);
        var document = GedReader.ReadFile(_absoluteGedcomPath);
        var drafted = QuotationStripper.Draft(document, folder.Findings, new ModelDraftLookup(ModelBuilder.Build(document)), request.MinLength);

        return request.Files.Write(drafted.Changeset, (written, reportWrittenTo, withReport) => new StripFindingQuotationsResult(
            written, reportWrittenTo, drafted.Changeset["items"]!.AsArray().Count, drafted.Report.Totals.Stripped,
            drafted.Report.Totals.Characters, drafted.Report.Totals.LeftAlone, folder.Findings.Count, folder.Unread)
        {
            Report = withReport ? drafted.Report : null,
        });
    }

    sealed record Request(string FindingsDir, int MinLength, CleanupFiles Files);

    bool TryReadRequest(StripFindingQuotationsArguments arguments, out Request? request, out string? error)
    {
        request = null;
        if (!ToolArguments.TryReadOptionalString(arguments.FindingsDir, "findingsDir", out string? folder, out error)) return false;
        if (!ToolArguments.TryReadOptionalInt(arguments.MinLength, "minLength", 0, int.MaxValue, 0, out int minLength, out error)) return false;
        if (string.IsNullOrWhiteSpace(folder))
        {
            error = "findingsDir must name an existing folder.";
            return false;
        }
        if (!_paths.TryRead(folder, "findingsDir", out string fullFolder, out error)) return false;
        if (!Directory.Exists(fullFolder))
        {
            error = $"findingsDir must name an existing folder; {fullFolder} is not one.";
            return false;
        }
        if (!CleanupFiles.TryRead(arguments.OutPath, arguments.ReportPath, arguments.Overwrite, _paths, out var files, out error))
            return false;

        request = new Request(fullFolder, minLength, files!);
        return true;
    }
}

public sealed record StripFindingQuotationsArguments(
    JsonElement FindingsDir, JsonElement OutPath, JsonElement ReportPath = default, JsonElement MinLength = default,
    JsonElement Overwrite = default);

public sealed record StripFindingQuotationsResult(
    string ChangesetWrittenTo, string? ReportWrittenTo, int Items, int Stripped, int Characters,
    IReadOnlyDictionary<string, int> LeftAlone, int FindingFiles, IReadOnlyList<string> UnreadFindingFiles)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QuotationStripReport? Report { get; init; }
}
