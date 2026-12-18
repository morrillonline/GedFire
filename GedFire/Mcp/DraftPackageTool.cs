using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GedCore;
using GedCore.Drafting;
using GedCore.Packages;
using GedCore.Policy;
using GedFire.Gen;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The draft_package MCP tool: presents finished changesets for review. It
// compiles nothing. Each changeset file (made by draft_changeset, then
// validated and corrected upstream) is checked once more against the bound
// document, and a changeset that does not pass fails the call with its errors
// named. When all pass, one proposal markdown file is written presenting the
// evidence behind each changeset, numbered in the order the paths were given.
// Never touches the GEDCOM file.
// ---------------------------------------------------------------------------

public sealed class DraftPackageTool
{
    public const string ToolName = "draft_package";

    public const string Title = "Draft Package";

    public const string Description =
        "Draft the proposal document that presents finished changesets for review. Takes changesetPaths, the " +
        "changeset files draft_changeset produced and that have already been validated (validate_changeset, " +
        "check_plausibility) and corrected, in the order they should be numbered, plus the proposal name and an " +
        "existing folder. Writes one markdown file, <folder>/<proposal>.md, the document the reviewer reads, from the exact " +
        "bytes it hashes: for each changeset, numbered so the reviewer can approve or deny it on its own, its Entry (each " +
        "person it writes on as a compiled genealogy prints them: what the tree holds and, in bold, what the changeset " +
        "writes, marked with the records behind it and a letter for each commentary), As the family page prints it (each " +
        "note, footnote commentary and withdrawn note), Claims (one row per fact, link or note it writes, with its records " +
        "and their grades), Identity (anchors, rivals, survey, cautions and difficulty, each stated once per changeset) and " +
        "Records (the records it cites, by number); then Records, every record the proposal cites listed once as R1, R2, ... " +
        "with its source, the search that found it (query, filters, hits, coverage and spellings, when its finding gave one), classes, grades and verbatim extract; with deadEndPaths, Searches that found nothing, one entry per dead end " +
        "(its id, source, query, filters, hits, coverage, spellings, accessed date and the results page's words), which no changeset " +
        "holds; and an empty Adjudication for the reviewer. With replaces, " +
        "the denied proposal and its changeset files, it is a fix pass: each changeset that shares findings with a denied " +
        "one opens with that changeset's ruling (read from the denied proposal's Adjudication, one line per changeset such " +
        "as \"- **deny 2** why\") and each claim changed, added and removed; claims, identity and records the fix did not " +
        "touch are named by number only. It compiles nothing: a changeset that does not validate " +
        "against this server's document, or that carries no findings, fails the call with its errors named, and " +
        "nothing is written; fix the findings and draft the changeset again. The changesets are also checked together, " +
        "and the call fails naming both items when two items grade one source, page and extract at different QUAYs (a drafted " +
        "citation's text is the excerpt its finding grades at that QUAY, else the whole extract), " +
        "when two new people share a first given name and surname (declare a truly distinct pair in sameNamePeople). Two items that write " +
        "contradicting dates or places on one birth, christening, death, burial, cremation or marriage are listed in warnings (GEN543), " +
        "which never refuse the package. With after, a list of {changesetPath, items}, each changeset is checked and " +
        "presented against the document as it will stand once those earlier changesets are applied, in order, in memory, " +
        "so a package that depends on an earlier one is checked before review; an earlier changeset that does not apply " +
        "fails every changeset with its errors. The result reports the proposal's " +
        "path and each changeset it presents, with the sha256 of the exact bytes presented. An existing proposal " +
        "file is replaced only when overwrite is true. Reads the document, writes nothing to it.";

    public const string InputSchemaJson = $$"""
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "changesetPaths": {
              "type": "array",
              "minItems": 1,
              "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
              "description": "Paths to the finished changesets, each written by draft_changeset and already validated. Their order sets the changeset numbers."
            },
            "folder": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "An existing folder to write the proposal into."
            },
            "proposal": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "The proposal's name, the file name written: <proposal>.md."
            },
            "overwrite": {
              "type": "boolean",
              "description": "Replace the proposal file if it already exists. Default false."
            },
            "sameNamePeople": {
              "type": "array",
              "items": {
                "type": "array",
                "items": { "type": "string", "pattern": "^@[^@]+@$" },
                "minItems": 2,
                "maxItems": 2
              },
              "description": "Pairs of new people, by placeholder xref, the package creates under names that share the first given name and surname but who are truly different people, such as a father and son both named John: [[\"@NewI_a@\", \"@NewI_b@\"]]. Any other such pair is refused."
            },
            "replaces": {
              "type": "object",
              "additionalProperties": false,
              "description": "A fix pass: the denied proposal this one answers, and its changeset files in the order it numbered them. Each changeset is paired with the denied changeset that shares the most findings with it.",
              "properties": {
                "proposalPath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "The denied proposal's markdown file; its Adjudication section holds the ruling on each changeset." },
                "changesetPaths": { "type": "array", "minItems": 1, "items": { "type": "string", "minLength": 1, "pattern": "\\S" }, "description": "The denied proposal's changeset files, in its order." }
              },
              "required": ["proposalPath", "changesetPaths"]
            },
            "deadEndPaths": {
              "type": "array",
              "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
              "description": "Dead end finding files (draft.purpose \"dead-end\"): searches that found nothing, listed for the reviewer under Searches that found nothing, after Records. Any other finding file is refused."
            },
            "after": {{PriorChangesets.SchemaJson}}
          },
          "required": ["changesetPaths", "folder", "proposal"]
        }
        """;

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "success": { "type": "boolean", "description": "true only when every changeset validated and the proposal was written." },
            "proposalPath": { "type": ["string", "null"], "description": "The proposal file written, or null." },
            "proposalSha256": { "type": ["string", "null"], "description": "Lowercase hex sha256 of the proposal's bytes." },
            "changesets": {
              "type": "array",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "number": { "type": "integer", "description": "The changeset's number in the proposal, by its position in changesetPaths." },
                  "path": { "type": "string" },
                  "sha256": { "type": ["string", "null"], "description": "Lowercase hex sha256 of the changeset file's bytes; null when it could not be read." },
                  "success": { "type": "boolean" },
                  "errors": { "type": "array", "items": { "type": "string" }, "description": "Why the changeset cannot be presented, each naming the file." }
                },
                "required": ["number", "path", "sha256", "success", "errors"]
              }
            },
            "errors": { "type": "array", "items": { "type": "string" }, "description": "Problems not tied to one changeset's validation: a rule that spans the package's items (one QUAY per source, page and extract; one name per new person), each naming both items and the cure; a changeset that carries no findings; or the proposal file that could not be written." },
            "warnings": { "type": "array", "items": { "type": "string" }, "description": "What the reviewer should see across the package's items, never a reason to refuse it: GEN543, two items that write contradicting dates or places on one single-valued fact (BIRT, CHR, DEAT, BURI, CREM or MARR) of one record, naming both items." }
          },
          "required": ["success", "proposalPath", "proposalSha256", "changesets", "errors", "warnings"]
        }
        """;

    readonly ChangesetValidator _validator;
    readonly ToolGate _gate;
    readonly string _documentPath;
    readonly ToolPaths _paths;

    public DraftPackageTool(string absoluteGedcomPath, ToolGate gate, ChangesetPolicy? policy = null)
    {
        if (string.IsNullOrEmpty(absoluteGedcomPath)) throw new ArgumentException("Path must not be empty.", nameof(absoluteGedcomPath));
        _validator = new ChangesetValidator(absoluteGedcomPath, policy);
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _documentPath = absoluteGedcomPath;
        _paths = new ToolPaths(absoluteGedcomPath);
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.CreatesFiles);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    // Arguments arrive as raw JsonElements so a wrong shape is reported by field name rather than failing inside the SDK binder.
    Task<CallToolResult> InvokeAsync(
        JsonElement? changesetPaths = null, JsonElement? folder = null, JsonElement? proposal = null,
        JsonElement? overwrite = null, JsonElement? sameNamePeople = null, JsonElement? replaces = null, JsonElement? deadEndPaths = null,
        JsonElement? after = null, CancellationToken cancellationToken = default)
        => HandleAsync(
            new DraftPackageArguments(changesetPaths ?? default, folder ?? default, proposal ?? default, overwrite ?? default)
            {
                SameNamePeople = sameNamePeople ?? default,
                Replaces = replaces ?? default,
                DeadEndPaths = deadEndPaths ?? default,
                After = after ?? default,
            },
            cancellationToken);

    public Task<CallToolResult> HandleAsync(DraftPackageArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, ct => Task.FromResult(Execute(arguments, ct)), cancellationToken);

    CallToolResult Execute(DraftPackageArguments arguments, CancellationToken cancellationToken)
    {
        if (!TryReadRequest(arguments, _paths, out var request, out string? error))
            return CallToolResults.Error(error!);
        if (!_paths.TryWrite(request!.ProposalPath, "proposal", out _, out error, extension: ".md"))
            return CallToolResults.Error(error!);

        var ready = new List<ProposalChangeset>();
        var read = new List<PackageChangeset>();
        var changesets = new List<PackageChangesetResult>();
        foreach (var (path, index) in request!.ChangesetPaths.Select((p, i) => (p, i + 1)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            changesets.Add(Check(index, path, request.After, ready, read, cancellationToken));
        }

        // The tree each changeset is checked and presented against: the document as the earlier changesets leave it.
        GedDocument Tree() => request.After.DocumentAfter(_documentPath, cancellationToken) ?? GedReader.ReadFile(_documentPath);
        var sources = new DocumentSources(Tree);
        var errors = new List<string>(PackageChecks.Check(read, sources, new PackageOptions(request.SameNamePeople)));
        var warnings = PackageChecks.Warnings(read, sources);
        string? proposalPath = null;
        string? proposalSha = null;
        if (changesets.All(c => c.Success) && errors.Count == 0)
        {
            var tree = new ModelProposalTree(ModelBuilder.Build(Tree()));
            var document = ProposalWriter.Write(request.Proposal, ready, tree, request.Replaces, request.DeadEnds);
            errors.AddRange(document.Errors);
            if (document.Success) (proposalPath, proposalSha) = WriteProposal(request, document.Markdown!, errors);
        }

        return CallToolResults.Success(
            new DraftPackageResult(proposalPath is not null && errors.Count == 0, proposalPath, proposalSha, changesets, errors) { Warnings = warnings },
            CallToolResults.JsonOptions);
    }

    PackageChangesetResult Check(
        int number, string path, PriorChangesets after, List<ProposalChangeset> ready, List<PackageChangeset> read,
        CancellationToken cancellationToken)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new PackageChangesetResult(number, path, null, false, [$"{path} could not be read: {ex.Message}"]);
        }

        string sha = Sha256Hex(bytes);
        using var reader = new StreamReader(new MemoryStream(bytes));
        string json = reader.ReadToEnd();
        var errors = _validator.Check(path, json, after, cancellationToken);
        if (errors.Count == 0)
        {
            ready.Add(new ProposalChangeset(path, sha, json));
            read.Add(new PackageChangeset(number, json));
        }
        return new PackageChangesetResult(number, path, sha, errors.Count == 0, errors);
    }

    static (string? Path, string? Sha256) WriteProposal(Request request, string markdown, List<string> errors)
    {
        byte[] bytes = new UTF8Encoding(false).GetBytes(markdown);
        string path = request.ProposalPath;
        if (ChangesetFileWriter.TryWrite(path, bytes, request.Overwrite, out string? writeError) is null)
        {
            errors.Add(writeError!);
            return (null, null);
        }
        return (path, Sha256Hex(bytes));
    }

    static ProposalChangeset Presented(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        using var reader = new StreamReader(new MemoryStream(bytes));
        return new ProposalChangeset(path, Sha256Hex(bytes), reader.ReadToEnd());
    }

    static string Sha256Hex(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    sealed record Request(
        IReadOnlyList<string> ChangesetPaths, string Folder, string Proposal, bool Overwrite, IReadOnlyList<SameNamePair> SameNamePeople)
    {
        public DeniedProposal? Replaces { get; init; }

        public IReadOnlyList<DraftFinding> DeadEnds { get; init; } = [];

        public PriorChangesets After { get; init; } = PriorChangesets.None;

        public string ProposalPath => Path.Combine(Folder, $"{Proposal}.md");
    }

    static bool TryReadRequest(DraftPackageArguments arguments, ToolPaths toolPaths, out Request? request, out string? error)
    {
        request = null;
        if (arguments.ChangesetPaths.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            error = "changesetPaths is required: an array of changeset file paths.";
            return false;
        }
        if (!ToolArguments.TryReadOptionalStringList(arguments.ChangesetPaths, "changesetPaths", out var names, out error)) return false;
        if (names.Count == 0)
        {
            error = "changesetPaths must name at least one changeset file.";
            return false;
        }

        if (!toolPaths.TryReadAll(names, "changesetPaths", out var paths, out error)) return false;
        if (paths.GroupBy(p => p, PathComparer).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            error = $"changesetPaths names {twice.Key} more than once.";
            return false;
        }

        if (!TryReadRequiredText(arguments.Folder, "folder", out string? folder, out error)) return false;
        if (!TryReadRequiredText(arguments.Proposal, "proposal", out string? proposal, out error)) return false;
        if (proposal!.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = $"proposal \"{proposal}\" cannot be used in a file name.";
            return false;
        }

        if (!toolPaths.TryWriteFolder(folder, "folder", out string fullFolder, out error)) return false;
        if (!Directory.Exists(fullFolder))
        {
            error = $"folder {fullFolder} does not exist.";
            return false;
        }

        if (!ToolArguments.TryReadOptionalBool(arguments.Overwrite, "overwrite", out bool overwrite, out error)) return false;
        if (!TryReadSameNamePeople(arguments.SameNamePeople, out var sameNamePeople, out error)) return false;
        if (!TryReadReplaces(arguments.Replaces, toolPaths, out var replaces, out error)) return false;
        if (!TryReadDeadEnds(arguments.DeadEndPaths, toolPaths, out var deadEnds, out error)) return false;
        if (!PriorChangesets.TryRead(arguments.After, toolPaths, out var after, out error)) return false;

        request = new Request(paths, fullFolder, proposal, overwrite, sameNamePeople) { Replaces = replaces, DeadEnds = deadEnds, After = after };
        return true;
    }

    // Only a valid dead end is shown as a search that found nothing; any other finding belongs in a changeset.
    static bool TryReadDeadEnds(JsonElement element, ToolPaths paths, out IReadOnlyList<DraftFinding> deadEnds, out string? error)
    {
        deadEnds = [];
        if (!ToolArguments.TryReadOptionalStringList(element, "deadEndPaths", out var names, out error)) return false;
        if (!paths.TryReadAll(names, "deadEndPaths", out var fullPaths, out error)) return false;
        var files = fullPaths.Select(FindingFileReader.ReadPath).ToList();
        var faults = files.SelectMany((file, i) =>
            !file.IsValid ? file.Errors.Select(e => $"deadEndPaths[{i}]: {e}")
            : !file.IsDeadEnd ? [$"deadEndPaths[{i}] {file.Name} is not a dead end (draft.purpose \"dead-end\"); a finding that found something is presented through its changeset."]
            : []).ToList();
        if (faults.Count > 0)
        {
            error = string.Join(" ", faults);
            return false;
        }
        deadEnds = [.. files.Select(f => f.Draft!)];
        return true;
    }

    // The denied proposal and its changesets, read whole, so the fix pass compares with exactly what was reviewed.
    static bool TryReadReplaces(JsonElement element, ToolPaths paths, out DeniedProposal? denied, out string? error)
    {
        denied = null;
        error = null;
        if (element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return true;
        if (element.ValueKind != JsonValueKind.Object || element.EnumerateObject().Any(p => p.Name is not ("proposalPath" or "changesetPaths")))
        {
            error = "replaces must be an object with proposalPath and changesetPaths, and nothing else.";
            return false;
        }
        if (!TryReadRequiredText(element.TryGetProperty("proposalPath", out var proposalPath) ? proposalPath : default, "replaces.proposalPath", out string? path, out error))
            return false;
        if (!ToolArguments.TryReadOptionalStringList(element.TryGetProperty("changesetPaths", out var list) ? list : default, "replaces.changesetPaths", out var names, out error))
            return false;
        if (names.Count == 0)
        {
            error = "replaces.changesetPaths must name the denied proposal's changeset files.";
            return false;
        }
        if (!paths.TryRead(path, "replaces.proposalPath", out string full, out error)) return false;
        if (!paths.TryReadAll(names, "replaces.changesetPaths", out var fullPaths, out error)) return false;
        try
        {
            var changesets = fullPaths.Select(Presented).ToList();
            denied = new DeniedProposal(Path.GetFileName(full), File.ReadAllText(full), changesets);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error = $"replaces could not be read: {ex.Message}";
            return false;
        }
    }

    static bool TryReadSameNamePeople(JsonElement element, out IReadOnlyList<SameNamePair> pairs, out string? error)
    {
        pairs = [];
        error = null;
        if (element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return true;
        const string shape = "sameNamePeople must be an array of pairs of placeholder xrefs, such as [[\"@NewI_a@\", \"@NewI_b@\"]]";
        if (element.ValueKind != JsonValueKind.Array)
        {
            error = $"{shape}.";
            return false;
        }

        var read = new List<SameNamePair>();
        int index = 0;
        foreach (var pair in element.EnumerateArray())
        {
            var xrefs = pair.ValueKind == JsonValueKind.Array ? pair.EnumerateArray().ToList() : [];
            if (xrefs.Count != 2 || xrefs.Any(x => x.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(x.GetString())))
            {
                error = $"{shape}; sameNamePeople[{index}] is not a pair of xrefs.";
                return false;
            }
            read.Add(new SameNamePair(xrefs[0].GetString()!.Trim(), xrefs[1].GetString()!.Trim()));
            index++;
        }
        pairs = read;
        return true;
    }

    static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    static bool TryReadRequiredText(JsonElement element, string field, out string? value, out string? error)
    {
        if (!ToolArguments.TryReadOptionalString(element, field, out value, out error)) return false;
        value = value?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            error = $"{field} is required.";
            return false;
        }
        return true;
    }
}

public sealed record DraftPackageArguments(JsonElement ChangesetPaths, JsonElement Folder, JsonElement Proposal, JsonElement Overwrite)
{
    public JsonElement SameNamePeople { get; init; }
    public JsonElement Replaces { get; init; }
    public JsonElement DeadEndPaths { get; init; }
    public JsonElement After { get; init; }
}

/// <summary>One changeset the proposal presents, or fails to: its number, path, the hash of its bytes, and why it cannot be presented.</summary>
public sealed record PackageChangesetResult(int Number, string Path, string? Sha256, bool Success, IReadOnlyList<string> Errors);

public sealed record DraftPackageResult(
    bool Success, string? ProposalPath, string? ProposalSha256, IReadOnlyList<PackageChangesetResult> Changesets, IReadOnlyList<string> Errors)
{
    /// <summary>What the reviewer should see across the package's items; never a reason to refuse it.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}
