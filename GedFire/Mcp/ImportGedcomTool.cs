using System.Text.Json;
using System.Text.Json.Serialization;
using GedCore.Import;
using GedCore.Matching;
using GedFire.Import;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The import_gedcom MCP tool: merges a GEDCOM or GEDZIP into this server's
// bound document, matching the people already there. It writes the document,
// so a real run is refused under --read-only; a dry run reports the same
// result and writes nothing, the document and media/ alike.
// ---------------------------------------------------------------------------

public sealed class ImportGedcomTool
{
    public const string ToolName = "import_gedcom";

    public const string Title = "Import GEDCOM";

    public const string Description =
        "Import a family tree exported from another program (a GEDCOM 5.5 or 7 .ged file, or a .gdz/.gedzip GEDZIP archive) " +
        "into this server's bound GEDCOM, merging it with the people already there. One call does the whole job: there is " +
        "no changeset and no review step. The source is read and upgraded in memory (nothing is written beside it) and " +
        "must pass the validate_document conformance checks: any Error stops the import before anything is written, and " +
        "each diagnostic is listed. Each source person is then correlated with match_record's machinery (name, dates, " +
        "places, and relatives already matched, repeated until no new match appears) as matched, new, or ambiguous; " +
        "nothing is written for an ambiguous person or the new people who hang on them, and each is listed with its " +
        "candidates and reason. Families match by their partners. A matched person or family gains only what the master " +
        "lacks: a fact, citation, note, relationship or media link. A source value that differs from the master's value " +
        "of the same fact is a conflict: the master's value stays and both are reported with their citations. Sources " +
        "are reused when title, author and publication match; notes that match once case, whitespace and punctuation are " +
        "ignored are not added again; citations keep the source's own page and grade. New records get new xrefs. Media " +
        "files are copied flat into media/ beside the GEDCOM under descriptive names (the same bytes are reused, a " +
        "different file with the same name gets a numeric suffix) and FILE paths are rewritten to them. Importing the " +
        "same tree again writes nothing. The result is verified as apply_changeset verifies (byte-stable round trip, " +
        "pointers, record counts, no uncited new source, no new conformance error) before the file is replaced. Pass " +
        "dryRun to preview; a real run is refused under --read-only. Pass reportPath to write the full result to a " +
        "file; the response is then only the counts, unless verbose is true.";

    public const string InputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "sourcePath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "The tree to import: a .ged (GEDCOM 5.5 or 7), .gdz or .gedzip file. It must lie inside the GEDCOM's folder, so copy it there first; media are read only from beside it or from inside a GEDZIP." },
            "dryRun": { "type": "boolean", "description": "Report what the import would do, writing nothing and copying no file. Default false." },
            "reportPath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "Write the full result, report included, to this file; the response then carries only the counts unless verbose is true. The folder must exist; refused when it is the GEDCOM file, or exists unless overwrite is true." },
            "overwrite": { "type": "boolean", "description": "Replace an existing file at reportPath. Default false." },
            "verbose": { "type": "boolean", "description": "With reportPath, return the full result as well. Default false." }
          },
          "required": ["sourcePath"]
        }
        """;

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "properties": {
            "success": { "type": "boolean" },
            "dryRun": { "type": "boolean" },
            "written": { "type": "boolean", "description": "True when the GEDCOM was replaced; false for a dry run, a failure, or an import that changed nothing." },
            "errors": { "type": "array", "items": { "type": "string" } },
            "counts": {
              "type": ["object", "null"],
              "description": "matchedPeople, newPeople, ambiguousPeople, heldPeople, conflictingPeople, matchedFamilies, newFamilies, skippedFamilies, factsAdded, citationsAdded, notesAdded, relationshipsAdded, mediaLinksAdded, mediaObjectsAdded, sourcesAdded, filesCopied, filesMissing. Null when the source failed its check."
            },
            "sourceDiagnostics": {
              "type": "array",
              "description": "The source's conformance findings: an Error stops the import; warnings are listed only.",
              "items": { "type": "object" }
            },
            "reportWrittenTo": { "type": ["string", "null"] },
            "report": {
              "type": "object",
              "description": "Absent when reportPath was given without verbose. matchedPeople and newPeople (source, master, name); ambiguousPeople (source, name, reason, candidates); heldPeople (source, name, reason); families (source, master, outcome matched/new/skipped, reason); conflicts (record, sourceRecord, fact, master and source each with value and citations); mediaFiles (source, destination, outcome copied/reused/missing/url)."
            }
          },
          "required": ["success", "dryRun", "written", "errors", "counts", "sourceDiagnostics", "reportWrittenTo"]
        }
        """;

    readonly string _absoluteGedcomPath;
    readonly ToolPaths _paths;
    readonly string _mediaFolder;
    readonly ToolGate _gate;
    readonly bool _readOnly;
    readonly NicknameDirectory _nicknames;

    /// <param name="mediaDirectory">The folder FILE paths are relative to; imported files go to its media/ folder.</param>
    public ImportGedcomTool(string absoluteGedcomPath, string mediaDirectory, ToolGate gate, bool readOnly, NicknameDirectory nicknames)
    {
        if (string.IsNullOrEmpty(absoluteGedcomPath)) throw new ArgumentException("Path must not be empty.", nameof(absoluteGedcomPath));
        _absoluteGedcomPath = absoluteGedcomPath;
        _paths = new ToolPaths(absoluteGedcomPath);
        _mediaFolder = Path.Combine(mediaDirectory, "media");
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _readOnly = readOnly;
        _nicknames = nicknames ?? throw new ArgumentNullException(nameof(nicknames));
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.Writes);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    Task<CallToolResult> InvokeAsync(
        JsonElement? sourcePath = null, JsonElement? dryRun = null, JsonElement? reportPath = null, JsonElement? overwrite = null,
        JsonElement? verbose = null, CancellationToken cancellationToken = default) =>
        HandleAsync(new ImportGedcomArguments(sourcePath ?? default, dryRun ?? default, reportPath ?? default, overwrite ?? default, verbose ?? default),
            cancellationToken);

    public Task<CallToolResult> HandleAsync(ImportGedcomArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, ct => Task.FromResult(Execute(arguments, ct)), cancellationToken);

    CallToolResult Execute(ImportGedcomArguments arguments, CancellationToken cancellationToken)
    {
        if (!ToolArguments.TryReadOptionalBool(arguments.DryRun, "dryRun", out bool dryRun, out string? error))
            return CallToolResults.Error(error!);
        if (_readOnly && !dryRun)
            return CallToolResults.Error(
                "This server was started with --read-only: import_gedcom may only preview. Pass dryRun: true, or restart " +
                "`gedfire mcp` without --read-only to import.");
        if (!TryReadSource(arguments.SourcePath, out string? source, out error)) return CallToolResults.Error(error!);
        if (!ReportFile.TryRead(arguments.ReportPath, arguments.Overwrite, arguments.Verbose, _paths, out var report, out error))
            return CallToolResults.Error(error!);

        ImportRun run;
        try
        {
            run = new GedcomImport(new PersonCorrelator(_nicknames))
                .Run(new ImportRequest(source!, _absoluteGedcomPath, _mediaFolder, dryRun), cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidDataException)
        {
            return CallToolResults.Error($"Could not import {source}: {ex.Message}");
        }
        return Respond(ImportGedcomResult.Of(run, dryRun), report);
    }

    const string CopyIntoFolder =
        "Copy the file to import into that folder (a GEDZIP, or the GEDCOM together with its media folder) and import it from there.";

    bool TryReadSource(JsonElement element, out string? source, out string? error)
    {
        source = null;
        if (!ToolArguments.TryReadOptionalString(element, "sourcePath", out string? path, out error)) return false;
        if (string.IsNullOrWhiteSpace(path))
        {
            error = "sourcePath is required: the .ged, .gdz or .gedzip file to import.";
            return false;
        }
        if (!_paths.TryRead(path, "sourcePath", CopyIntoFolder, out string full, out error)) return false;
        source = full;
        if (!File.Exists(source))
            error = $"sourcePath {source} does not exist.";
        else if (_paths.IsGedcom(source))
            error = $"sourcePath {source} is this server's own GEDCOM; import a different file.";
        return error is null;
    }

    static CallToolResult Respond(ImportGedcomResult result, ReportRequest? report)
    {
        if (report is null) return CallToolResults.Success(result, CallToolResults.JsonOptions);
        var full = result with { ReportWrittenTo = report.FullPath };
        if (!ReportFile.TryWrite(full, report, out string? error))
            return CallToolResults.Success(result with { Errors = [.. result.Errors, $"report not written: {error}"] }, CallToolResults.JsonOptions);
        return CallToolResults.Success(report.Verbose ? full : full with { Report = null }, CallToolResults.JsonOptions);
    }
}

public sealed record ImportGedcomArguments(
    JsonElement SourcePath, JsonElement DryRun = default, JsonElement ReportPath = default, JsonElement Overwrite = default,
    JsonElement Verbose = default);

public sealed record ImportGedcomResult(
    bool Success, bool DryRun, bool Written, IReadOnlyList<string> Errors, ImportCounts? Counts,
    IReadOnlyList<ConformanceFinding> SourceDiagnostics)
{
    public string? ReportWrittenTo { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImportReport? Report { get; init; }

    public static ImportGedcomResult Of(ImportRun run, bool dryRun) =>
        new(run.Success, dryRun, run.Written, run.Errors, run.Report?.Counts,
            [.. run.SourceDiagnostics.Select(d => new ConformanceFinding(d.Severity.ToString(), d.Code, d.Message, d.Xref, d.Tag))])
        {
            Report = run.Report,
        };
}
