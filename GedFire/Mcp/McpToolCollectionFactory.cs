using GedCore.Matching;
using GedCore.Policy;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// Builds every tool the server advertises. apply_changeset is always
// registered, even under --read-only: it refuses each call itself rather
// than disappearing, so a client that cached the tool list before a config
// change gets an explicit refusal instead of an unknown-tool error.
// ---------------------------------------------------------------------------

public static class McpToolCollectionFactory
{
    sealed record Registration(
        ToolDefinition Definition, Func<ToolContext, McpServerTool>? Bound = null,
        Func<ToolGate, McpServerTool>? Standalone = null)
    {
        public bool RequiresDocument => Standalone is null;

        // A tool that runs either way is bound whenever a document is given.
        public McpServerTool Create(ToolContext? context = null) => (context, Bound, Standalone) switch
        {
            ({ } bound, { } create, _) => create(bound),
            (_, _, { } standalone) => standalone(context?.Gate ?? new ToolGate()),
            _ => throw new ArgumentException($"{Definition.Name} requires a GEDCOM document."),
        };
    }

    static readonly IReadOnlyList<Registration> Registrations =
    [
        new(new(ApplyChangesetTool.ToolName, ApplyChangesetTool.Description,
                ApplyChangesetTool.InputSchemaJson, ApplyChangesetTool.OutputSchemaJson, ToolBehavior.Writes),
            s => new ApplyChangesetTool(s.DocumentPath, s.Gate, s.ReadOnly, s.Policy).ToMcpServerTool()),
        new(new(CheckPlausibilityTool.ToolName, CheckPlausibilityTool.Description,
                CheckPlausibilityTool.InputSchemaJson, CheckPlausibilityTool.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            s => new CheckPlausibilityTool(s.DocumentPath, s.Gate, s.Policy).ToMcpServerTool()),
        new(new(CorrelateFindingTool.ToolName, CorrelateFindingTool.Description,
                CorrelateFindingTool.InputSchemaJson, CorrelateFindingTool.OutputSchemaJson, ToolBehavior.EditsFiles),
            s => new CorrelateFindingTool(s.Session, s.Gate, s.Policy).ToMcpServerTool()),
        new(new(DateCalcTool.ToolName, DateCalcTool.Description,
                DateCalcTool.InputSchemaJson, DateCalcTool.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            Standalone: gate => new DateCalcTool(gate).ToMcpServerTool()),
        new(new(DescribeChangesetOpsTool.ToolName, DescribeChangesetOpsTool.Description,
                DescribeChangesetOpsTool.InputSchemaJson, DescribeChangesetOpsTool.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            Standalone: gate => new DescribeChangesetOpsTool(gate).ToMcpServerTool()),
        new(new(DescribeSchemasTool.ToolName, DescribeSchemasTool.Description,
                DescribeSchemasTool.InputSchemaJson, DescribeSchemasTool.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            Standalone: gate => new DescribeSchemasTool(gate).ToMcpServerTool()),
        new(new(DraftChangesetTool.ToolName, DraftChangesetTool.Description,
                DraftChangesetTool.InputSchemaJson, DraftChangesetTool.OutputSchemaJson, ToolBehavior.CreatesFiles),
            s => new DraftChangesetTool(s.Session, s.Gate, s.Policy).ToMcpServerTool()),
        new(new(DraftCorrelationTool.ToolName, DraftCorrelationTool.Description,
                DraftCorrelationTool.InputSchemaJson, DraftCorrelationTool.OutputSchemaJson, ToolBehavior.CreatesFiles),
            s => new DraftCorrelationTool(s.Session, s.Gate, s.Nicknames).ToMcpServerTool()),
        new(new(DraftPackageTool.ToolName, DraftPackageTool.Description,
                DraftPackageTool.InputSchemaJson, DraftPackageTool.OutputSchemaJson, ToolBehavior.CreatesFiles),
            s => new DraftPackageTool(s.DocumentPath, s.Gate, s.Policy).ToMcpServerTool()),
        new(new(FindPersonTool.ToolName, FindPersonTool.Description,
                FindPersonSchemas.InputSchemaJson, FindPersonSchemas.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            s => new FindPersonTool(s.Session, s.Gate, s.Nicknames).ToMcpServerTool()),
        new(new(GetDocumentStatsTool.ToolName, GetDocumentStatsTool.Description,
                GetDocumentStatsTool.InputSchemaJson, GetDocumentStatsTool.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            s => new GetDocumentStatsTool(s.Session, s.Gate).ToMcpServerTool()),
        new(new(GetRecordTool.ToolName, GetRecordTool.Description,
                GetRecordTool.InputSchemaJson, GetRecordTool.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            s => new GetRecordTool(s.Session, s.Gate, s.MediaDirectory).ToMcpServerTool()),
        new(new(GetRecordsTool.ToolName, GetRecordsTool.Description,
                GetRecordsTool.InputSchemaJson, GetRecordsTool.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            s => new GetRecordsTool(s.Session, s.Gate, s.MediaDirectory).ToMcpServerTool()),
        new(new(ImportGedcomTool.ToolName, ImportGedcomTool.Description,
                ImportGedcomTool.InputSchemaJson, ImportGedcomTool.OutputSchemaJson, ToolBehavior.Writes),
            s => new ImportGedcomTool(s.DocumentPath, s.MediaDirectory, s.Gate, s.ReadOnly, s.Nicknames).ToMcpServerTool()),
        new(new(MatchRecordTool.ToolName, MatchRecordTool.Description,
                MatchRecordTool.InputSchemaJson, MatchRecordTool.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            s => new MatchRecordTool(s.Session, s.Gate, s.Nicknames).ToMcpServerTool()),
        new(new(PriceCardsTool.ToolName, PriceCardsTool.Description,
                PriceCardsTool.InputSchemaJson, PriceCardsTool.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            s => new PriceCardsTool(s.Session, s.Gate).ToMcpServerTool()),
        new(new(ResearchBriefTool.ToolName, ResearchBriefTool.Description,
                ResearchBriefTool.InputSchemaJson, ResearchBriefTool.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            s => new ResearchBriefTool(s.Session, s.Gate, s.DocumentPath, s.MediaDirectory).ToMcpServerTool()),
        new(new(SelectTargetsTool.ToolName, SelectTargetsTool.Description,
                SelectTargetsTool.InputSchemaJson, SelectTargetsTool.OutputSchemaJson, ToolBehavior.ReadOnlyNonIdempotent),
            s => new SelectTargetsTool(s.Session, s.Gate).ToMcpServerTool()),
        new(new(StripFindingQuotationsTool.ToolName, StripFindingQuotationsTool.Description,
                StripFindingQuotationsTool.InputSchemaJson, StripFindingQuotationsTool.OutputSchemaJson, ToolBehavior.CreatesFiles),
            s => new StripFindingQuotationsTool(s.DocumentPath, s.Gate).ToMcpServerTool()),
        new(new(StripPagePathsTool.ToolName, StripPagePathsTool.Description,
                StripPagePathsTool.InputSchemaJson, StripPagePathsTool.OutputSchemaJson, ToolBehavior.CreatesFiles),
            s => new StripPagePathsTool(s.DocumentPath, s.Gate, s.Policy).ToMcpServerTool()),
        new(new(ValidateChangesetTool.ToolName, ValidateChangesetTool.Description,
                ValidateChangesetTool.InputSchemaJson, ValidateChangesetTool.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            s => new ValidateChangesetTool(s.DocumentPath, s.Gate, s.Policy).ToMcpServerTool()),
        new(new(ValidateDocumentTool.ToolName, ValidateDocumentTool.Description,
                ValidateDocumentTool.InputSchemaJson, ValidateDocumentTool.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            s => new ValidateDocumentTool(s.DocumentPath, s.Gate).ToMcpServerTool()),
        new(new(ValidateFindingTool.ToolName, ValidateFindingTool.Description,
                ValidateFindingTool.InputSchemaJson, ValidateFindingTool.OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent),
            s => new ValidateFindingTool(s.Session, s.Gate, s.Policy).ToMcpServerTool(),
            gate => new ValidateFindingTool(null, gate).ToMcpServerTool()),
    ];

    static readonly IReadOnlyDictionary<string, Registration> ByName = Registrations.ToDictionary(r => r.Definition.Name, StringComparer.Ordinal);

    public static IReadOnlyList<Tool> Describe() => [.. Registrations.Select(r => r.Definition.Describe())];

    public static Tool? Describe(string name) => ByName.TryGetValue(name, out var registration) ? registration.Definition.Describe() : null;

    public static bool RequiresDocument(string name) => Find(name).RequiresDocument;

    public static McpServerTool CreateStandalone(string name)
    {
        var registration = Find(name);
        if (registration.RequiresDocument) throw new ArgumentException($"{name} requires a GEDCOM document.", nameof(name));
        return registration.Create();
    }

    public static McpServerTool Create(string name, ToolContext context) => Find(name).Create(context);

    public static McpServerPrimitiveCollection<McpServerTool> Create(ToolContext context) =>
        [.. Registrations.Select(r => r.Create(context))];

    public static McpServerPrimitiveCollection<McpServerTool> Create(
        DocumentSession session, ToolGate gate, NicknameDirectory nicknames,
        string documentPath, string mediaDirectory, bool readOnly, ChangesetPolicy? policy = null) =>
        Create(new ToolContext(session, documentPath)
        {
            Gate = gate,
            Nicknames = nicknames,
            MediaDirectory = mediaDirectory,
            ReadOnly = readOnly,
            Policy = policy,
        });

    static Registration Find(string name) => ByName.TryGetValue(name, out var registration)
        ? registration
        : throw new ArgumentException($"Unknown tool: {name}", nameof(name));
}
