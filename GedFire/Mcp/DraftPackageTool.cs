using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GedCore;
using GedCore.Apply;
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
        "Write the proposal a reviewer reads, <folder>/<proposal>.md, from finished changesets made by draft_changeset. " +
        "Each is numbered to be approved or denied on its own, with its Entry (held facts plain, written ones bold), " +
        "As the family page prints it (the sentences and card rows it adds or rewords, and its notes and commentary), " +
        "Claims, Identity and Records; then every record once with its source, search, grades and verbatim extract, " +
        "the dead ends from deadEndPaths under Searches that found nothing, and an empty Adjudication. With replaces, " +
        "it is a fix pass that shows each denial and only what the fix changed. A changeset that does not validate " +
        "against this server's document (as after leaves it), or carries no findings, fails the call, and nothing is " +
        "written. So do two items that grade one source, page and extract at different QUAYs, or two new people with " +
        "one first given name and surname not paired in sameNamePeople. Contradicting dates or places on one vital " +
        "event are only listed in warnings (GEN543). The result gives the proposal's path and each changeset's sha256. " +
        "Reads the GEDCOM, never writes it.";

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
            var printed = WithPrintedPages(ready, request.After.BytesAfter(_documentPath, cancellationToken), cancellationToken);
            var document = ProposalWriter.Write(request.Proposal, printed, tree, request.Replaces, request.DeadEnds);
            errors.AddRange(document.Errors);
            if (document.Success) (proposalPath, proposalSha) = WriteProposal(request, document.Markdown!, errors);
        }

        return CallToolResults.Success(
            new DraftPackageResult(proposalPath is not null && errors.Count == 0, proposalPath, proposalSha, changesets, errors) { Warnings = warnings },
            CallToolResults.JsonOptions);
    }

    // Each changeset is applied in memory to the document it was checked against, and the family pages compared.
    static List<ProposalChangeset> WithPrintedPages(
        IReadOnlyList<ProposalChangeset> changesets, byte[] document, CancellationToken cancellationToken)
    {
        var before = ModelBuilder.Build(GedReader.Read(document));
        return [.. changesets.Select(changeset =>
        {
            var parsed = Changeset.Read(changeset.Json).Changeset!;
            var applied = ChangesetApplier.Run(
                document, parsed, [.. parsed.Items.Select(i => i.Number)], dryRun: false, cancellationToken: cancellationToken);
            var after = ModelBuilder.Build(GedReader.Read(applied.OutputBytes ?? document));
            return changeset with { Printed = FamilyPageText.Changes(before, after) };
        })];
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
