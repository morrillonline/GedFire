using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using GedCore.Points;
using GedFire.Schemas;
using GedFire.TargetSelection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The price_cards MCP tool: says which research cards a surname study's scope
// withholds, by the same rule select_targets deals by and validate_changeset
// prices by. Read-only; it prices no changeset.
// ---------------------------------------------------------------------------

public sealed class PriceCardsTool
{
    public const string ToolName = "price_cards";

    public const string Title = "Price Cards";

    public const string Description =
        "Price research cards against a surname study's scope, without a changeset: for each card, in input order, whether " +
        "the scope deals it (inScope) and, when it does not, the reason validate_changeset gives for the same card with the same " +
        "studySurnames (\"out of study scope: …\"). The scope is judged on the bound document, by the rule select_targets and " +
        "validate_changeset use: someone who bears a study surname gets every card; the spouse of such a person gets only " +
        "Enrich person, and New child for a family whose husband bears one; anyone else gets none. A New child card is judged " +
        "on its family when it names one. points repeats the card's points when it is in scope (for an Enrich person card " +
        "with no single named fact, the points per gap; bonus is not added) and is 0 when it is not. A card whose xref is not " +
        "a person in the document fails the call. Writes nothing.";

    public static readonly string InputSchemaJson = SchemaComposer.Compose("""
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "cards": { "type": "array", "minItems": 1, "description": "The cards to price. Give cards or cardsPath, not both." },
            "cardsPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "Path to a JSON file holding {\"cards\": [...]} (gedfire schema cards). Give cards or cardsPath, not both."
            },
            "studySurnames": {
              "type": "array",
              "minItems": 1,
              "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
              "description": "The surnames of the study, as select_targets and validate_changeset take them."
            }
          },
          "required": ["studySurnames"]
        }
        """, schema => schema["properties"]!["cards"]!["items"] = JsonNode.Parse(ChangesetToolSchemas.CardJson));

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "cards": {
              "type": "array",
              "description": "One entry per input card, in input order.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "xref": { "type": "string", "description": "The card's xref, unchanged." },
                  "class": { "type": "string", "description": "The card's class, unchanged." },
                  "inScope": { "type": "boolean", "description": "false when the study's scope withholds the card." },
                  "points": { "type": "integer", "description": "The card's points when inScope; 0 when not." },
                  "reason": { "type": "string", "description": "Present only when inScope is false: the text validate_changeset gives in pointsPreview.notClosed[].reason." }
                },
                "required": ["xref", "class", "inScope", "points"]
              }
            }
          },
          "required": ["cards"]
        }
        """;

    readonly DocumentSession _session;
    readonly ToolGate _gate;
    readonly ToolPaths _paths;

    public PriceCardsTool(DocumentSession session, ToolGate gate)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _paths = new ToolPaths(session.DocumentPath);
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    Task<CallToolResult> InvokeAsync(
        JsonElement? cards = null, JsonElement? cardsPath = null, JsonElement? studySurnames = null,
        CancellationToken cancellationToken = default) =>
        HandleAsync(new PriceCardsArguments(cards ?? default, cardsPath ?? default, studySurnames ?? default), cancellationToken);

    public Task<CallToolResult> HandleAsync(PriceCardsArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, ct => ExecuteAsync(arguments, ct), cancellationToken);

    async Task<CallToolResult> ExecuteAsync(PriceCardsArguments arguments, CancellationToken cancellationToken)
    {
        if (!ArgumentFile.TryResolve(arguments.Cards, "cards", arguments.CardsPath, "cardsPath", _paths, out var cards, out string? error))
            return CallToolResults.Error(error!);
        if (!PointsCardReader.TryRead(cards, out var cardList, out error))
            return CallToolResults.Error(error!);
        if (cardList is null || cardList.Count == 0)
            return CallToolResults.Error("give cards or cardsPath: a non-empty array of cards.");
        if (!StudyScopeArgument.TryRead(arguments.StudySurnames, out var scope, out error))
            return CallToolResults.Error(error!);
        if (scope is null)
            return CallToolResults.Error($"{StudyScopeArgument.Name} is required: the surnames of the study, such as [\"Ashworth\"].");

        var tree = (await _session.GetSnapshotAsync(cancellationToken).ConfigureAwait(false)).Model;
        for (int index = 0; index < cardList.Count; index++)
            if (!tree.Individuals.ContainsKey(cardList[index].Xref))
                return CallToolResults.Error($"cards[{index}].xref {cardList[index].Xref} is not a person in the document.");

        return CallToolResults.Success(new PriceCardsResult([.. cardList.Select(card => Price(card, scope.WithheldReason(tree, card, card.Family)))]),
            CallToolResults.JsonOptions);
    }

    static PricedCard Price(PointsCard card, string? withheld) =>
        new(card.Xref, card.Class, withheld is null, withheld is null ? card.Points : 0, withheld);
}

public sealed record PriceCardsArguments(JsonElement Cards, JsonElement CardsPath, JsonElement StudySurnames);

public sealed record PriceCardsResult(IReadOnlyList<PricedCard> Cards);

public sealed record PricedCard(
    string Xref, string Class, bool InScope, int Points,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason);
