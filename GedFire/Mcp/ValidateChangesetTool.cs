using System.Text.Json;
using GedCore.Policy;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The validate_changeset MCP tool: dry-runs a proposal changeset against the
// bound document without writing anything -- the identical check
// apply_changeset performs before it writes, exposed as its own read-only,
// no-confirmation tool so an agent can preview (and re-preview) a changeset
// freely. Always available, even when the server was started with
// --read-only. See ChangesetToolSupport for the execution path shared with
// apply_changeset.
// ---------------------------------------------------------------------------

public sealed class ValidateChangesetTool
{
    public const string ToolName = "validate_changeset";

    public const string Title = "Validate Changeset";

    public const string Description =
        "Dry-run a proposal changeset against this server's bound GEDCOM document without writing anything: " +
        "validates every selected op -- target xrefs resolve, fact selectors are unambiguous, cited sources " +
        "resolve, provenance requirements hold, new-person duplicate detection -- and reports the same " +
        "success/log/errors shape apply_changeset would, but the file is never touched. Call this to check a " +
        "changeset, or re-check it after edits, before calling apply_changeset with the same arguments. Always " +
        "available, even on a server started with --read-only. When the server was started with a policy file, " +
        "every violation of it (banned phrases, a death place " +
        "with no death evidence) is reported as an error here, so it surfaces at the dry run. Pass \"cards\" to " +
        "get pointsPreview: which research cards the changeset closes by what it writes to the tree (cards may be " +
        "given inline or by cardsPath, a file holding {\"cards\": [...]}); an Enrich person card is paid by the rule select_targets " +
        "priced it by, a New child card belongs to one family, and with studySurnames no card outside a surname study's scope is closed. " +
        "Pass reportPath to write the full result " +
        "JSON to a file a script can read; the response is then only a digest of its counts, unless verbose is true. " +
        "When every selected op is a deleteCitationText, the result carries stripOnly: true with strippedCitations and " +
        "strippedCharacters, so the run is seen to change no genealogical content; when every selected op is a " +
        "deleteCitationPagePart, it carries pageOnly: true with pagesChanged. " +
        "Pass after, a list of {changesetPath, items}, to check this changeset against the document as it will stand once " +
        "those earlier changesets are applied, in order, in memory; nothing is written, and an earlier changeset that does " +
        "not apply fails the run with its own errors. The changeset is first held to the changeset contract, version " +
        $"{GedCore.Contract.ChangesetDialect.SchemaVersion} (describe_schemas, changeset): an unknown " +
        "field, a singular citation, an object value, a payload the fact's tag does not take, an inline person, an undeclared " +
        "or unnamed new person, a date that is not a GEDCOM 7 date, or a value outside its field's allowed values or range " +
        "fails the run with errors naming each path and its fix, exactly as apply_changeset refuses it. " +
        "A changeset written by an earlier release is drafted again with draft_changeset.";

    public static readonly string InputSchemaJson = ChangesetToolSchemas.InputSchemaWithCardsJson;
    public static readonly string OutputSchemaJson = ChangesetToolSchemas.OutputSchemaWithPreviewJson;

    readonly string _absoluteGedcomPath;
    readonly ToolGate _gate;
    readonly ChangesetPolicy? _policy;
    readonly ToolPaths _paths;

    public ValidateChangesetTool(string absoluteGedcomPath, ToolGate gate, ChangesetPolicy? policy = null)
    {
        _policy = policy;
        if (string.IsNullOrEmpty(absoluteGedcomPath)) throw new ArgumentException("Path must not be empty.", nameof(absoluteGedcomPath));
        _absoluteGedcomPath = absoluteGedcomPath;
        _paths = new ToolPaths(absoluteGedcomPath);
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    // The delegate McpServerTool.Create binds arguments to and invokes.
    Task<CallToolResult> InvokeAsync(
        string changesetPath, string items, JsonElement? cards = null, JsonElement? cardsPath = null,
        JsonElement? reportPath = null, JsonElement? overwrite = null, JsonElement? verbose = null,
        JsonElement? after = null, JsonElement? studySurnames = null, CancellationToken cancellationToken = default)
        => HandleAsync(
            new ValidateChangesetArguments(
                changesetPath, items, cards ?? default, cardsPath ?? default, reportPath ?? default, overwrite ?? default,
                verbose ?? default, after ?? default) { StudySurnames = studySurnames ?? default },
            cancellationToken);

    /// <summary>
    /// The tool's actual behavior, reachable directly without any MCP
    /// protocol machinery: admission through ToolGate, then the work itself.
    /// Never throws: every failure becomes an isError CallToolResult, the
    /// same last-chance-handler pattern as the other document tools.
    /// </summary>
    public Task<CallToolResult> HandleAsync(string changesetPath, string items, CancellationToken cancellationToken) =>
        HandleAsync(new ValidateChangesetArguments(changesetPath, items), cancellationToken);

    public Task<CallToolResult> HandleAsync(
        string changesetPath, string items, JsonElement cards, CancellationToken cancellationToken) =>
        HandleAsync(new ValidateChangesetArguments(changesetPath, items, cards), cancellationToken);

    public Task<CallToolResult> HandleAsync(
        string changesetPath, string items, JsonElement cards, JsonElement cardsPath, CancellationToken cancellationToken) =>
        HandleAsync(new ValidateChangesetArguments(changesetPath, items, cards, cardsPath), cancellationToken);

    public Task<CallToolResult> HandleAsync(ValidateChangesetArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, ct => Task.FromResult(Execute(arguments, ct)), cancellationToken);

    CallToolResult Execute(ValidateChangesetArguments arguments, CancellationToken cancellationToken)
    {
        if (!ArgumentFile.TryResolve(arguments.Cards, "cards", arguments.CardsPath, "cardsPath", _paths, out var cards, out string? error))
            return CallToolResults.Error(error!);
        if (!PointsCardReader.TryRead(cards, out var cardList, out error))
            return CallToolResults.Error(error!);
        if (!StudyScopeArgument.TryRead(arguments.StudySurnames, out var scope, out error))
            return CallToolResults.Error(error!);
        if (scope is not null && cardList is null)
            return CallToolResults.Error($"{StudyScopeArgument.Name} needs cards or cardsPath: it scopes the points preview.");
        if (!ReportFile.TryRead(arguments.ReportPath, arguments.Overwrite, arguments.Verbose, _paths, out var report, out error))
            return CallToolResults.Error(error!);
        if (!PriorChangesets.TryRead(arguments.After, _paths, out var after, out error))
            return CallToolResults.Error(error!);
        if (!_paths.TryRead(arguments.ChangesetPath, "changesetPath", out string fullChangeset, out error))
            return CallToolResults.Error(error!);

        return ChangesetToolSupport.Execute(
            _absoluteGedcomPath, fullChangeset, arguments.Items, dryRun: true, cancellationToken, _policy, cardList,
            report, after, scope);
    }
}

public sealed record ValidateChangesetArguments(
    string ChangesetPath, string Items, JsonElement Cards = default, JsonElement CardsPath = default,
    JsonElement ReportPath = default, JsonElement Overwrite = default, JsonElement Verbose = default, JsonElement After = default)
{
    public JsonElement StudySurnames { get; init; }
}
