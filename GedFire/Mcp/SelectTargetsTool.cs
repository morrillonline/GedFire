using System.Text.Json;
using GedFire.Gen;
using GedFire.TargetSelection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The select_targets MCP tool: the `gedfire select-targets` command as a tool.
// Same gap detection, same draw, same document as the command's wanted.json,
// returned as the result instead of written to a file and without the GEDCOM
// path. The draw is seeded from the clock exactly as the command's is. With
// explicit xrefs there is no draw at all: the given people are scored
// deterministically and draw.seed is null.
// ---------------------------------------------------------------------------

public sealed class SelectTargetsTool
{
    public const string ToolName = "select_targets";

    public const string Title = "Select Research Targets";
    public const int MaxXrefs = 500;

    public const string Description =
        "Deal research cards: gaps worth points (new parent, spouse or child, enrich a person, biography). Draw " +
        "people at random by surname, or score given xrefs. Writes nothing.";

    public const string InputSchemaJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "people": {
              "type": "integer",
              "minimum": 1,
              "description": "How many people to draw; each brings every card that pays for them. Required unless xrefs is given."
            },
            "surnames": {
              "type": "array",
              "minItems": 1,
              "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
              "description": "Surnames to draw targets for, e.g. [\"Ashworth\", \"Ashwirth\"]. Required unless xrefs is given."
            },
            "xrefs": {
              "type": "array",
              "minItems": 1,
              "maxItems": 500,
              "items": { "type": "string", "pattern": "^@[^@]+@$", "minLength": 3 },
              "description": "Score exactly these people instead of drawing. Not with people or surnames."
            },
            "maxMotherAgeAtMarriage": {
              "type": "integer",
              "minimum": 1,
              "maximum": 150,
              "default": 50,
              "description": "Withhold a childless couple's New child card when the wife's youngest possible age at the marriage is at least this. Default 50."
            },
            "minMarriageYears": {
              "type": "integer",
              "minimum": 0,
              "maximum": 100,
              "default": 1,
              "description": "Withhold New child when the marriage could not have lasted this many years. Default 1; 0 turns it off."
            },
            "includeSuppressed": {
              "type": "boolean",
              "default": false,
              "description": "With xrefs: also deal cards the anchor, never-married and childless-couple rules withhold."
            },
            "studySurnames": {
              "type": "array",
              "minItems": 1,
              "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
              "description": "A surname study's surnames; cards outside its scope are suppressed."
            },
            "scopeXrefs": {
              "type": "array",
              "minItems": 1,
              "maxItems": 5000,
              "items": { "type": "string", "pattern": "^@[^@]+@$", "minLength": 3 },
              "description": "With xrefs, in place of studySurnames: a study's people by xref; only they get cards."
            },
            "belowQuay": {
              "type": "integer",
              "minimum": 1,
              "maximum": 3,
              "description": "With xrefs: also score cited facts whose best QUAY is below this."
            }
          },
          "oneOf": [
                          { "required": ["people", "surnames"] },
            { "required": ["xrefs"] }
          ]
        }
        """;

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "properties": {
            "generated": { "type": "string", "description": "UTC date of the draw, yyyy-MM-dd." },
            "surnames": { "type": "array", "items": { "type": "string" }, "description": "Empty when xrefs was given." },
            "totalCandidates": { "type": "integer", "minimum": 0, "description": "Eligible gap cards before the draw, excluding suppressedCards and Biography cards." },
            "count": { "type": "integer", "minimum": 0, "description": "Cards returned in targets, across every drawn person; the people drawn can be fewer than requested." },
            "targets": { "type": "array", "items": { "type": "object" } },
            "suppressedCards": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "xref": { "type": "string" },
                  "name": { "type": "string" },
                  "cardType": { "type": "string" },
                  "reason": { "type": "string" }
                },
                "required": ["xref", "name", "cardType", "reason"]
              },
              "description": "Cards withheld, with the rule and values behind each."
            },
            "xrefsWithoutGaps": {
              "type": "array",
              "items": { "type": "string" },
              "description": "Only with xrefs: the input xrefs that got no card at all. A named man always gets at least his Biography card."
            },
            "draw": {
              "type": "object",
              "properties": {
                "seed": { "type": ["integer", "null"], "description": "Null when xrefs was given: nothing was drawn." },
                "legendaryDiscards": { "type": "array", "items": { "type": "object" } }
              },
              "required": ["seed", "legendaryDiscards"]
            }
          },
          "required": ["generated", "surnames", "totalCandidates", "count", "targets", "suppressedCards", "draw"]
        }
        """;

    readonly DocumentSession _session;
    readonly ToolGate _gate;

    public SelectTargetsTool(DocumentSession session, ToolGate gate)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.ReadOnlyNonIdempotent);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    // Arguments arrive as raw JsonElements so a wrong shape is reported by
    // field name in ExecuteAsync rather than failing inside the SDK binder.
    Task<CallToolResult> InvokeAsync(
        JsonElement? people = null, JsonElement? surnames = null, JsonElement? xrefs = null,
        JsonElement? maxMotherAgeAtMarriage = null, JsonElement? minMarriageYears = null, JsonElement? includeSuppressed = null,
        JsonElement? studySurnames = null, JsonElement? scopeXrefs = null, JsonElement? belowQuay = null,
        CancellationToken cancellationToken = default)
        => HandleAsync(new SelectTargetsArguments
        {
            People = people ?? default,
            Surnames = surnames ?? default,
            Xrefs = xrefs ?? default,
            MaxMotherAgeAtMarriage = maxMotherAgeAtMarriage ?? default,
            MinMarriageYears = minMarriageYears ?? default,
            IncludeSuppressed = includeSuppressed ?? default,
            StudySurnames = studySurnames ?? default,
            ScopeXrefs = scopeXrefs ?? default,
            BelowQuay = belowQuay ?? default,
        }, cancellationToken);

    public Task<CallToolResult> HandleAsync(
        JsonElement people, JsonElement surnames, JsonElement xrefs, CancellationToken cancellationToken) =>
        HandleAsync(new SelectTargetsArguments { People = people, Surnames = surnames, Xrefs = xrefs }, cancellationToken);

    public Task<CallToolResult> HandleAsync(SelectTargetsArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, ct => ExecuteAsync(arguments, ct), cancellationToken);

    async Task<CallToolResult> ExecuteAsync(SelectTargetsArguments arguments, CancellationToken cancellationToken)
    {
        bool hasXrefs = arguments.Xrefs.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);
        if (!TryReadRules(arguments, hasXrefs, out var rules, out string? error))
            return CallToolResults.Error(error!);
        if (hasXrefs) return await ExecuteForXrefsAsync(arguments, rules, cancellationToken).ConfigureAwait(false);

        var people = arguments.People;
        if (people.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return CallToolResults.Error("people is required: a positive integer, the number of people to draw.");
        if (!ToolArguments.TryReadOptionalInt(people, "people", 1, int.MaxValue, 1, out int peopleCount, out error))
            return CallToolResults.Error(error!);
        if (!ToolArguments.TryReadOptionalStringList(arguments.Surnames, "surnames", out var surnameList, out error))
            return CallToolResults.Error(error!);
        if (surnameList.Count == 0)
            return CallToolResults.Error("surnames is required: an array with at least one surname such as [\"Ashworth\"].");

        var snapshot = await _session.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        var suppressedCards = new List<SuppressedCard>();
        var candidates = GapDetector.Detect(snapshot.Model, surnameList, suppressedCards, rules);
        var draw = DuplicateAnnotator.Annotate(
          TargetDrawer.DrawPack(snapshot.Model, candidates, peopleCount, DateTime.UtcNow.Ticks, suppressedCards, rules),
          snapshot.MatchIndex, cancellationToken);

        string json = WantedFileWriter.ToJson(surnameList, candidates.Count, draw);
        return Success(json);
    }

    static bool TryReadRules(SelectTargetsArguments arguments, bool hasXrefs, out GapRules rules, out string? error)
    {
        rules = GapRules.Default;
        var defaults = NewChildLimits.Default;
        if (!ToolArguments.TryReadOptionalInt(arguments.MaxMotherAgeAtMarriage, "maxMotherAgeAtMarriage", 1, 150,
                defaults.MaxMotherAgeAtMarriage, out int maxAge, out error) ||
            !ToolArguments.TryReadOptionalInt(arguments.MinMarriageYears, "minMarriageYears", 0, 100,
                defaults.MinMarriageYears, out int minYears, out error) ||
            !ToolArguments.TryReadOptionalBool(arguments.IncludeSuppressed, "includeSuppressed", out bool includeSuppressed, out error) ||
            !StudyScopeArgument.TryReadEither(arguments.StudySurnames, arguments.ScopeXrefs, out var scope, out error) ||
            !BelowQuayArgument.TryRead(arguments.BelowQuay, out int? belowQuay, out error))
            return false;
        if (includeSuppressed && !hasXrefs)
        {
            error = "includeSuppressed needs xrefs: only a person named explicitly can be forced past a rule.";
            return false;
        }
        if (scope is PeopleScope && !hasXrefs)
        {
            error = $"{StudyScopeArgument.PeopleName} needs xrefs: a study that names its people scores them by xrefs, with no draw.";
            return false;
        }
        if (belowQuay is not null && !hasXrefs)
        {
            error = $"{BelowQuayArgument.Name} needs xrefs: a low QUAY deals a card only to a person named explicitly.";
            return false;
        }

        rules = new GapRules
        {
            NewChild = new NewChildLimits(maxAge, minYears), IncludeSuppressed = includeSuppressed, Scope = scope, BelowQuay = belowQuay,
        };
        return true;
    }

    // No draw: score exactly the given people, so the result is deterministic.
    async Task<CallToolResult> ExecuteForXrefsAsync(SelectTargetsArguments arguments, GapRules rules, CancellationToken cancellationToken)
    {
        if (arguments.People.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null) ||
            arguments.Surnames.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
            return CallToolResults.Error("xrefs cannot be combined with people or surnames: it scores exactly the given people, with no draw.");
        if (!ToolArguments.TryReadXrefList(arguments.Xrefs, "xrefs", MaxXrefs, out var list, out string? error))
            return CallToolResults.Error(error!);

        var snapshot = await _session.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        var people = new List<GedIndividual>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string xref in list)
        {
            if (!snapshot.Model.Individuals.TryGetValue(xref, out var person))
                return CallToolResults.Error($"xrefs: {xref} is not a person in this document.");
            if (seen.Add(xref)) people.Add(person);
        }

        var scored = NamedPeopleScorer.Score(people, snapshot.MatchIndex, rules, cancellationToken);
        var carded = scored.Targets.Select(t => t.Xref).ToHashSet(StringComparer.Ordinal);
        var withoutCards = people.Select(p => p.Xref).Where(x => !carded.Contains(x)).ToList();

        return Success(WantedFileWriter.ToJsonForXrefs(withoutCards, scored));
    }

    static CallToolResult Success(string json)
    {
        using var document = JsonDocument.Parse(json);
        return CallToolResults.Success(document.RootElement.Clone(), CallToolResults.JsonOptions);
    }
}
