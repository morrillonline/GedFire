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
        "Dry-run a changeset against this server's bound GEDCOM document without writing anything: the same changeset-contract " +
        $"check (version {GedCore.Contract.ChangesetDialect.SchemaVersion}, describe_schemas changeset), op validation, policy check " +
        "and post-apply verification apply_changeset performs, reported in the same success/log/errors shape. Call it to check a " +
        "changeset, or re-check it after edits, before calling apply_changeset with the same arguments. Always available, even " +
        "with --read-only. Options: cards or cardsPath adds pointsPreview, the drawn cards the changeset closes; earned: true adds " +
        "earned and earnedTotal, every card the changeset earns, drawn or not; after checks it against the document as earlier " +
        "changesets will leave it; reportPath writes the full result to a file and returns a digest. A run that only strips " +
        "citation text or page parts says so (stripOnly, pageOnly). A changeset written by an earlier release is drafted again " +
        "with draft_changeset.";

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
        JsonElement? after = null, JsonElement? studySurnames = null, JsonElement? earned = null, JsonElement? scopeXrefs = null,
        CancellationToken cancellationToken = default)
        => HandleAsync(
            new ValidateChangesetArguments(
                changesetPath, items, cards ?? default, cardsPath ?? default, reportPath ?? default, overwrite ?? default,
                verbose ?? default, after ?? default)
            {
                StudySurnames = studySurnames ?? default, Earned = earned ?? default, ScopeXrefs = scopeXrefs ?? default,
            },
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
        if (!EarnedArgument.TryRead(arguments.Earned, arguments.StudySurnames, arguments.ScopeXrefs, cardsGiven: cardList is not null,
                out var earned, out var scope, out error))
            return CallToolResults.Error(error!);
        if (!ReportFile.TryRead(arguments.ReportPath, arguments.Overwrite, arguments.Verbose, _paths, out var report, out error))
            return CallToolResults.Error(error!);
        if (!PriorChangesets.TryRead(arguments.After, _paths, out var after, out error))
            return CallToolResults.Error(error!);
        if (!_paths.TryRead(arguments.ChangesetPath, "changesetPath", out string fullChangeset, out error))
            return CallToolResults.Error(error!);

        return ChangesetToolSupport.Execute(
            _absoluteGedcomPath, fullChangeset, arguments.Items, dryRun: true, cancellationToken, _policy, cardList,
            report, after, scope, earned: earned);
    }
}

public sealed record ValidateChangesetArguments(
    string ChangesetPath, string Items, JsonElement Cards = default, JsonElement CardsPath = default,
    JsonElement ReportPath = default, JsonElement Overwrite = default, JsonElement Verbose = default, JsonElement After = default)
{
    public JsonElement StudySurnames { get; init; }

    public JsonElement Earned { get; init; }

    public JsonElement ScopeXrefs { get; init; }
}
