using System.Text.Json;
using GedCore;
using GedCore.Validate;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The research_brief MCP tool: one person's whole research dispatch packet in
// a single call — the full record, one-line kin, the gaps select_targets
// would score, duplicate candidates, standing plausibility findings, and all
// note texts — replacing the get_record + get_records(kin) + find_person fan
// every research task starts with. Reads the document only.
// ---------------------------------------------------------------------------

public sealed class ResearchBriefTool
{
    public const string ToolName = "research_brief";

    static readonly string[] AcceptedCardTypes =
        ["new-parent", "new-spouse", "new-child", "enrich-person", "enrich-birth", "enrich-death", "enrich-marriage"];

    public const string Description =
        "One call for everything research on a person starts with, instead of a get_record plus a " +
        "get_records over every relative plus a find_person duplicate pass. Returns, for the given xref: " +
        "person (the full record detail get_record returns, facts with dates, places, citations, and notes); " +
        "kin (parents, siblings, spouses with marriage date and place, and children, each as a one-line " +
        "{xref, name, born, died} summary, not a full record); gaps (exactly the targets select_targets " +
        "would report for this person, in the same record shape, so the caller sees what would score, " +
        "including a man's Biography card, even when he has no other card); suppressedCards (the cards select_targets " +
        "would withhold for this person, with the same reasons, such as a New child card a couple almost certainly " +
        "could not win); " +
        "possibleDuplicateOf and possibleDuplicateCount (the same-person candidates select_targets computes, " +
        "best first); plausibility (the findings check_plausibility's rules raise about this person or their " +
        "families as the document stands — age anomalies, event-order problems); and notes (the person's " +
        "NOTE texts plus NOTE texts on their families, where research remarks often live). An optional " +
        "cardType — new-parent, new-spouse, new-child, enrich-person, enrich-birth, enrich-death, or " +
        "enrich-marriage — adds an emphasis section: for new-spouse, the children whose other parent is " +
        "unrecorded; for enrich-birth/enrich-death/enrich-person, the dated facts that bound the missing " +
        "vital. A person with no kin, no notes, and no duplicates returns empty arrays, not errors. With household: true " +
        "it also prices the household in one call: household lists each person in kin with exactly the cards and " +
        "suppressedCards select_targets in xrefs mode deals that person alone, and totals gives personPoints (the score " +
        "of the person's own gaps), householdPoints (the score of every household card) and relativesWithCards. " +
        "studySurnames holds the person's gaps and every household card to a surname study's scope, as select_targets " +
        "does; scopeXrefs, in its place, holds them to the people a study names, as select_targets does. With generations " +
        "({direction: \"ancestors\" or \"descendants\", count, surnames?}) the brief also lists, in generations, the person's " +
        "ancestors up to count generations or descendants down to count, each once at the nearest generation (1 for parents " +
        "or children) with the xrefs of their spouses; with surnames the walk goes on only from people born with one of them, " +
        "so a line ends at, and still lists, a person born to another name. Those people and their spouses are the scopeXrefs " +
        "of an ancestor or descendant study. External " +
        "research files and prior search attempts are out of scope: the caller merges those itself. Reads " +
        "the document only; writes nothing.";

    public const string InputSchemaJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "xref": {
              "type": "string",
              "minLength": 1,
              "description": "The person's xref, e.g. \"@I123@\". Must be a person in this document."
            },
            "cardType": {
              "type": "string",
              "enum": ["new-parent", "new-spouse", "new-child", "enrich-person", "enrich-birth", "enrich-death", "enrich-marriage"],
              "description": "Optional research-card type to emphasize (case and spacing ignored)."
            },
            "household": {
              "type": "boolean",
              "description": "Price the household: add household, each person in kin with the cards select_targets in xrefs mode deals them alone, and totals. Default false."
            },
            "studySurnames": {
              "type": "array",
              "minItems": 1,
              "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
              "description": "The surnames of a surname study, as select_targets takes them: the person's gaps and every household card are held to the study's scope, and a card outside it is listed in suppressedCards with a reason starting \"out of study scope:\"."
            },
            "scopeXrefs": {
              "type": "array",
              "minItems": 1,
              "maxItems": 5000,
              "items": { "type": "string", "pattern": "^@[^@]+@$", "minLength": 3 },
              "description": "In place of studySurnames: the people of a study that names them, as select_targets takes them. The person's gaps and every household card of someone not listed are withheld and listed in suppressedCards with a reason starting \"out of study scope:\"."
            },
            "generations": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "direction": { "type": "string", "enum": ["ancestors", "descendants"] },
                "count": { "type": "integer", "minimum": 1, "maximum": 30, "description": "How many generations to walk." },
                "surnames": {
                  "type": "array",
                  "minItems": 1,
                  "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
                  "description": "Walk on only from people born with one of these surnames; omit to follow every line."
                }
              },
              "required": ["direction", "count"],
              "description": "List the person's ancestors or descendants in generations."
            }
          },
          "required": ["xref"]
        }
        """;

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "properties": {
            "xref": { "type": "string" },
            "cardType": { "type": ["string", "null"], "description": "The normalized cardType echoed back, or null." },
            "person": { "type": "object", "description": "The full person record, in the exact shape get_record returns." },
            "kin": {
              "type": "object",
              "properties": {
                "parents": { "type": "array", "items": { "$ref": "#/$defs/kinSummary" } },
                "siblings": { "type": "array", "items": { "$ref": "#/$defs/kinSummary" } },
                "spouses": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "familyXref": { "type": "string" },
                      "spouse": { "oneOf": [{ "$ref": "#/$defs/kinSummary" }, { "type": "null" }] },
                      "marriageDate": { "type": ["string", "null"] },
                      "marriagePlace": { "type": ["string", "null"] }
                    },
                    "required": ["familyXref", "spouse", "marriageDate", "marriagePlace"]
                  }
                },
                "children": { "type": "array", "items": { "$ref": "#/$defs/kinSummary" } }
              },
              "required": ["parents", "siblings", "spouses", "children"]
            },
            "gaps": {
              "type": "array",
              "items": { "type": "object" },
              "description": "Exactly the targets select_targets would report for this person, in the same record shape (duplicates are not annotated here; see possibleDuplicateOf)."
            },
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
              "description": "The cards select_targets would withhold for this person, with the same reasons, e.g. a New child card for a family where the wife was past childbearing age at the marriage."
            },
            "possibleDuplicateOf": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": { "xref": { "type": "string" }, "score": { "type": "number" } },
                "required": ["xref", "score"]
              },
              "description": "Up to three best GEN301 duplicate candidates, best first, as select_targets computes them."
            },
            "possibleDuplicateCount": { "type": "integer" },
            "plausibility": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "code": { "type": "string" },
                  "severity": { "type": "string" },
                  "message": { "type": "string" },
                  "xref": { "type": ["string", "null"] }
                },
                "required": ["code", "severity", "message", "xref"]
              },
              "description": "Findings anchored on this person or their families, as the document stands."
            },
            "notes": {
              "type": "object",
              "properties": {
                "person": { "type": "array", "items": { "type": "string" } },
                "families": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "xref": { "type": "string" },
                      "texts": { "type": "array", "items": { "type": "string" } }
                    },
                    "required": ["xref", "texts"]
                  }
                }
              },
              "required": ["person", "families"]
            },
            "emphasis": {
              "type": ["object", "null"],
              "properties": {
                "childrenWithUnknownOtherParent": { "type": ["array", "null"], "items": { "$ref": "#/$defs/kinSummary" } },
                "birthBoundingFacts": { "type": ["array", "null"], "items": { "$ref": "#/$defs/briefFact" } },
                "deathBoundingFacts": { "type": ["array", "null"], "items": { "$ref": "#/$defs/briefFact" } }
              },
              "description": "Present only when cardType was given."
            },
            "household": {
              "type": "array",
              "description": "Only with household: one entry per person in kin (parents, siblings, spouses, children), in kin's order, each person once.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "xref": { "type": "string" },
                  "name": { "type": "string" },
                  "relation": { "type": "string", "enum": ["parent", "sibling", "spouse", "child"] },
                  "cards": { "type": "array", "items": { "type": "object" }, "description": "Exactly the targets select_targets returns for { xrefs: [xref], studySurnames }; empty for a relative with no gap or outside the study's scope." },
                  "suppressedCards": { "type": "array", "items": { "type": "object" }, "description": "Exactly the suppressedCards select_targets returns for that call." }
                },
                "required": ["xref", "name", "relation", "cards", "suppressedCards"]
              }
            },
            "totals": {
              "type": "object",
              "additionalProperties": false,
              "description": "Only with household.",
              "properties": {
                "personPoints": { "type": "integer", "description": "The sum of the score of the person's own gaps." },
                "householdPoints": { "type": "integer", "description": "The sum of the score of every household card." },
                "relativesWithCards": { "type": "integer", "description": "How many household entries hold at least one card." }
              },
              "required": ["personPoints", "householdPoints", "relativesWithCards"]
            },
            "generations": {
              "type": "object",
              "additionalProperties": false,
              "description": "Only with generations: the people the walk reached, nearest generation first.",
              "properties": {
                "direction": { "type": "string", "enum": ["ancestors", "descendants"] },
                "count": { "type": "integer" },
                "surnames": { "type": "array", "items": { "type": "string" } },
                "people": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "additionalProperties": false,
                    "properties": {
                      "xref": { "type": "string" },
                      "name": { "type": "string" },
                      "generation": { "type": "integer", "minimum": 1 },
                      "spouses": { "type": "array", "items": { "type": "string" }, "description": "The xrefs of the person's spouses." }
                    },
                    "required": ["xref", "name", "generation", "spouses"]
                  }
                }
              },
              "required": ["direction", "count", "surnames", "people"]
            }
          },
          "required": ["xref", "cardType", "person", "kin", "gaps", "suppressedCards", "possibleDuplicateOf", "possibleDuplicateCount", "plausibility", "notes"],
          "$defs": {
            "kinSummary": {
              "type": "object",
              "properties": {
                "xref": { "type": "string" },
                "name": { "type": "string" },
                "born": { "type": ["string", "null"] },
                "died": { "type": ["string", "null"] }
              },
              "required": ["xref", "name", "born", "died"]
            },
            "briefFact": {
              "type": "object",
              "properties": {
                "tag": { "type": "string" },
                "date": { "type": ["string", "null"] },
                "place": { "type": ["string", "null"] }
              },
              "required": ["tag", "date", "place"]
            }
          }
        }
        """;

    readonly DocumentSession _session;
    readonly ToolGate _gate;
    readonly string _absoluteGedcomPath;
    readonly ResearchBriefBuilder _builder;

    public ResearchBriefTool(DocumentSession session, ToolGate gate, string absoluteGedcomPath, string mediaDirectory)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        if (string.IsNullOrEmpty(absoluteGedcomPath)) throw new ArgumentException("Path must not be empty.", nameof(absoluteGedcomPath));
        _absoluteGedcomPath = absoluteGedcomPath;
        _builder = new ResearchBriefBuilder(mediaDirectory);
    }

    public McpServerTool ToMcpServerTool() =>
        new ToolDefinition(ToolName, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent)
            .CreateTool(InvokeAsync);

    Task<CallToolResult> InvokeAsync(
        string xref, string? cardType = null, JsonElement? household = null, JsonElement? studySurnames = null,
        JsonElement? scopeXrefs = null, JsonElement? generations = null, CancellationToken cancellationToken = default)
        => HandleAsync(new ResearchBriefArguments(xref, cardType)
        {
            Household = household ?? default, StudySurnames = studySurnames ?? default,
            ScopeXrefs = scopeXrefs ?? default, Generations = generations ?? default,
        }, cancellationToken);

    public Task<CallToolResult> HandleAsync(string xref, string? cardType, CancellationToken cancellationToken) =>
        HandleAsync(new ResearchBriefArguments(xref, cardType), cancellationToken);

    public Task<CallToolResult> HandleAsync(ResearchBriefArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, ct => ExecuteAsync(arguments, ct), cancellationToken);

    async Task<CallToolResult> ExecuteAsync(ResearchBriefArguments arguments, CancellationToken cancellationToken)
    {
        string trimmed = arguments.Xref?.Trim() ?? "";
        if (trimmed.Length == 0)
            return CallToolResults.Error("xref must be a non-blank person xref, e.g. \"@I123@\".");

        if (!TryNormalizeCardType(arguments.CardType, out string? normalizedCardType, out string? error))
            return CallToolResults.Error(error!);
        if (!ToolArguments.TryReadOptionalBool(arguments.Household, "household", out bool household, out error))
            return CallToolResults.Error(error!);
        if (!StudyScopeArgument.TryReadEither(arguments.StudySurnames, arguments.ScopeXrefs, out var scope, out error))
            return CallToolResults.Error(error!);
        if (!GenerationsArgument.TryRead(arguments.Generations, out var walk, out error))
            return CallToolResults.Error(error!);

        var snapshot = await _session.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (!snapshot.Model.Individuals.TryGetValue(trimmed, out var person))
            return CallToolResults.Error($"xref: {trimmed} is not a person in this document.");

        IReadOnlyList<GedDiagnostic> findings;
        try
        {
            // The checker works on the parsed document, not the model; scoping
            // the duplicate rule to this xref keeps the sweep cheap (and its
            // pairs are discarded anyway in favor of possibleDuplicateOf).
            var doc = GedReader.ReadFile(_absoluteGedcomPath);
            findings = PlausibilityChecker.Check(
                doc, new HashSet<string>([trimmed], StringComparer.Ordinal), cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return CallToolResults.Error($"Could not open '{_absoluteGedcomPath}': {ex.Message}");
        }

        var brief = _builder.Build(snapshot, person, normalizedCardType, findings, cancellationToken, scope, household, walk);
        return CallToolResults.Success(brief, CallToolResults.JsonOptions);
    }

    // Case and spacing are ignored, matching how points cards read the same vocabulary.
    static bool TryNormalizeCardType(string? cardType, out string? normalized, out string? error)
    {
        normalized = null;
        error = null;
        if (string.IsNullOrWhiteSpace(cardType)) return true;

        string candidate = cardType.Trim().ToLowerInvariant().Replace(' ', '-');
        if (AcceptedCardTypes.Contains(candidate))
        {
            normalized = candidate;
            return true;
        }
        error = $"cardType must be one of {string.Join(", ", AcceptedCardTypes)}, got \"{cardType}\".";
        return false;
    }
}

/// <summary>research_brief's arguments: the person, an optional card type to emphasize, and the optional household pricing, study scope and generation walk.</summary>
public sealed record ResearchBriefArguments(string Xref, string? CardType = null)
{
    public JsonElement Household { get; init; }
    public JsonElement StudySurnames { get; init; }
    public JsonElement ScopeXrefs { get; init; }
    public JsonElement Generations { get; init; }
}
