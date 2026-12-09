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

    public const string Description =
        "Draft the removal of the quoted text that findings put into the tree. Walks every citation of every person and " +
        "family (facts and attributes, family events, names, notes, and the family's own citations) and drafts a changeset " +
        "of deleteCitationText ops, one item per record, removing the DATA.TEXT of each citation whose text came from a " +
        "finding: some finding under findingsDir has the citation's source (by source.ref, or the title draft_changeset " +
        "reuses) and its page as locator, and every part of the text (split on \" … \", the separator the drafter joined " +
        "quotations with) is in that finding's extract word for word, or, for a text joining quotations of several " +
        "findings of the page, each part is in one of them. Each citation keeps its source, page, grade and commentary. " +
        "Left alone, with the reason: a citation with no page, one no finding of its source and page has (" +
        QuotationStripper.NoFinding + "), one whose text is not in their extracts (" + QuotationStripper.NotInExtract +
        "), one shorter than minLength, one no op can select (a person's own citation, a fact no value, date and place " +
        "pick out, a note whose text another note shares, two citations quoting the same text), a blank text, a QUAY " +
        "outside 0 to 3, and garbled text. The " +
        "changeset carries a findings table with each named finding's extract, and validate_changeset reports it as " +
        "stripOnly; review, validate and apply it like any other. A second run on the cleaned tree drafts no items. " +
        "Every .json file under findingsDir, subfolders included, is read as a finding file; one with no readable " +
        "draft is listed in unreadFindingFiles. outPath must be a new file unless overwrite is true. With reportPath " +
        "the full result, report included, is written there and the response leaves the report out.";

    public const string InputSchemaJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "findingsDir": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "The folder of finding files (gedfire schema finding-file), read with its subfolders." },
            "outPath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "Where to write the changeset. Refused when it is this server's GEDCOM file, or exists unless overwrite is true." },
            "reportPath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "Write the full result, report included, to this file; the response then leaves the report out. The folder must exist; refused when it is the GEDCOM file or outPath, or exists unless overwrite is true." },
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
              "description": "Absent when reportPath was given. stripped lists each citation the changeset strips (record, structure, source, page, quay, the findings its text came from, characters); leftAlone lists each quoted citation left alone, with its reason; totals counts both.",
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
    readonly ToolGate _gate;

    public StripFindingQuotationsTool(string absoluteGedcomPath, ToolGate gate)
    {
        if (string.IsNullOrEmpty(absoluteGedcomPath)) throw new ArgumentException("Path must not be empty.", nameof(absoluteGedcomPath));
        _absoluteGedcomPath = absoluteGedcomPath;
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
    }

    public McpServerTool ToMcpServerTool() =>
        new ToolDefinition(ToolName, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.CreatesFiles)
            .CreateTool(InvokeAsync);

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

        var folder = FindingFolderReader.Read(request!.FindingsDir);
        var document = GedReader.ReadFile(_absoluteGedcomPath);
        var drafted = QuotationStripper.Draft(document, folder.Findings, new ModelDraftLookup(ModelBuilder.Build(document)), request.MinLength);

        string? written = ChangesetFileWriter.TryWrite(
            request.OutPath, ChangesetFileWriter.Serialize(drafted.Changeset), request.Overwrite, out error);
        if (written is null) return CallToolResults.Error(error!);

        var result = new StripFindingQuotationsResult(
            written, null, drafted.Changeset["items"]!.AsArray().Count, drafted.Report.Totals.Stripped,
            drafted.Report.Totals.Characters, drafted.Report.Totals.LeftAlone, folder.Findings.Count, folder.Unread)
        {
            Report = drafted.Report,
        };
        if (request.Report is null) return CallToolResults.Success(result, CallToolResults.JsonOptions);

        var reported = result with { ReportWrittenTo = request.Report.FullPath };
        if (!ReportFile.TryWrite(reported, request.Report, out error))
            return CallToolResults.Error($"The changeset was written to {written}, but the report was not: {error}");
        return CallToolResults.Success(reported with { Report = null }, CallToolResults.JsonOptions);
    }

    sealed record Request(string FindingsDir, string OutPath, ReportRequest? Report, int MinLength, bool Overwrite);

    // Every path is checked before any work is done, so a bad one fails cleanly up front.
    bool TryReadRequest(StripFindingQuotationsArguments arguments, out Request? request, out string? error)
    {
        request = null;
        if (!ToolArguments.TryReadOptionalString(arguments.FindingsDir, "findingsDir", out string? folder, out error)) return false;
        if (!ToolArguments.TryReadOptionalString(arguments.OutPath, "outPath", out string? outPath, out error)) return false;
        if (!ToolArguments.TryReadOptionalBool(arguments.Overwrite, "overwrite", out bool overwrite, out error)) return false;
        if (!ToolArguments.TryReadOptionalInt(arguments.MinLength, "minLength", 0, int.MaxValue, 0, out int minLength, out error)) return false;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder.Trim()))
        {
            error = $"findingsDir must name an existing folder{(string.IsNullOrWhiteSpace(folder) ? "" : $"; {Path.GetFullPath(folder.Trim())} is not one")}.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(outPath))
        {
            error = "outPath is required: where to write the changeset.";
            return false;
        }
        string fullOut = Path.GetFullPath(outPath.Trim());
        if (GedcomOverwriteGuard.Refusal(fullOut, "outPath", _absoluteGedcomPath) is { } refusal)
        {
            error = refusal;
            return false;
        }
        if (File.Exists(fullOut) && !overwrite)
        {
            error = $"outPath {fullOut} already exists; pass overwrite: true to replace it.";
            return false;
        }
        if (!ReportFile.TryRead(arguments.ReportPath, arguments.Overwrite, default, _absoluteGedcomPath, out var report, out error)) return false;
        if (report is not null && report.FullPath == fullOut)
        {
            error = "reportPath must differ from outPath.";
            return false;
        }

        request = new Request(Path.GetFullPath(folder.Trim()), fullOut, report, minLength, overwrite);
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
