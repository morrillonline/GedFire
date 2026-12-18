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
        new(ApplyChangesetTool.Definition,
            s => new ApplyChangesetTool(s.DocumentPath, s.Gate, s.ReadOnly, s.Policy).ToMcpServerTool()),
        new(CheckPlausibilityTool.Definition,
            s => new CheckPlausibilityTool(s.DocumentPath, s.Gate, s.Policy).ToMcpServerTool()),
        new(CorrelateFindingTool.Definition,
            s => new CorrelateFindingTool(s.Session, s.Gate, s.Policy).ToMcpServerTool()),
        new(DateCalcTool.Definition,
            Standalone: gate => new DateCalcTool(gate).ToMcpServerTool()),
        new(DescribeChangesetOpsTool.Definition,
            Standalone: gate => new DescribeChangesetOpsTool(gate).ToMcpServerTool()),
        new(DescribeSchemasTool.Definition,
            Standalone: gate => new DescribeSchemasTool(gate).ToMcpServerTool()),
        new(DraftChangesetTool.Definition,
            s => new DraftChangesetTool(s.Session, s.Gate, s.Policy).ToMcpServerTool()),
        new(DraftCorrelationTool.Definition,
            s => new DraftCorrelationTool(s.Session, s.Gate, s.Nicknames).ToMcpServerTool()),
        new(DraftPackageTool.Definition,
            s => new DraftPackageTool(s.DocumentPath, s.Gate, s.Policy).ToMcpServerTool()),
        new(FindPersonTool.Definition,
            s => new FindPersonTool(s.Session, s.Gate, s.Nicknames).ToMcpServerTool()),
        new(GetDocumentStatsTool.Definition,
            s => new GetDocumentStatsTool(s.Session, s.Gate).ToMcpServerTool()),
        new(GetRecordTool.Definition,
            s => new GetRecordTool(s.Session, s.Gate, s.MediaDirectory).ToMcpServerTool()),
        new(GetRecordsTool.Definition,
            s => new GetRecordsTool(s.Session, s.Gate, s.MediaDirectory).ToMcpServerTool()),
        new(ImportGedcomTool.Definition,
            s => new ImportGedcomTool(s.DocumentPath, s.MediaDirectory, s.Gate, s.ReadOnly, s.Nicknames).ToMcpServerTool()),
        new(MatchRecordTool.Definition,
            s => new MatchRecordTool(s.Session, s.Gate, s.Nicknames).ToMcpServerTool()),
        new(PriceCardsTool.Definition,
            s => new PriceCardsTool(s.Session, s.Gate).ToMcpServerTool()),
        new(ResearchBriefTool.Definition,
            s => new ResearchBriefTool(s.Session, s.Gate, s.DocumentPath, s.MediaDirectory).ToMcpServerTool()),
        new(SelectTargetsTool.Definition,
            s => new SelectTargetsTool(s.Session, s.Gate).ToMcpServerTool()),
        new(StripFindingQuotationsTool.Definition,
            s => new StripFindingQuotationsTool(s.DocumentPath, s.Gate).ToMcpServerTool()),
        new(StripPagePathsTool.Definition,
            s => new StripPagePathsTool(s.DocumentPath, s.Gate, s.Policy).ToMcpServerTool()),
        new(ValidateChangesetTool.Definition,
            s => new ValidateChangesetTool(s.DocumentPath, s.Gate, s.Policy).ToMcpServerTool()),
        new(ValidateDocumentTool.Definition,
            s => new ValidateDocumentTool(s.DocumentPath, s.Gate).ToMcpServerTool()),
        new(ValidateFindingTool.Definition,
            s => new ValidateFindingTool(s.Session, s.Gate, s.Policy).ToMcpServerTool(),
            gate => new ValidateFindingTool(null, gate, paths: ToolPaths.Within(Directory.GetCurrentDirectory())).ToMcpServerTool()),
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
