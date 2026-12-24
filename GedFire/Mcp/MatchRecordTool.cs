using System.Text.Json;
using GedCore.Matching;
using GedFire.Match;
using GedFire.Schemas;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The match_record MCP tool: scores one whole structured historical record
// (a census household, an obituary's survivors, a probate's heirs) against
// the bound document in a single call, replacing the one-find_person-per-name
// survey. Reads the document only; deterministic for the same input.
// ---------------------------------------------------------------------------

public sealed class MatchRecordTool
{
    public const string ToolName = "match_record";

    public const string Title = "Match Record";

    public const string Description =
        "Score a whole historical record (household, heirs, survivors) against the tree in one call. Give its " +
        "persons, stated relationships and event, or findingPath. Returns for each person ranked candidates, " +
        "contradictions, excluded same-name people and a verdict: single, weak, candidates or none. You decide the " +
        "match.";

    public static readonly string InputSchemaJson = SchemaComposer.Compose("""
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "findingPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "A finding file whose record slot supplies persons, relationships and event, in place of persons."
            },
            "focus": {
              "type": "integer",
              "minimum": 0,
              "description": "Index of the one person to identify. Omit to identify every person; the others still contribute their names as kin either way."
            },
            "maxCandidates": {
              "type": "integer",
              "minimum": 1,
              "maximum": 20,
              "description": "Most candidates returned per person, default 5. The verdict, confident match and runner-up are decided first."
            },
            "compact": {
              "type": "boolean",
              "description": "Return shorter candidate and survey rows, without subscores."
            }
          }
        }
        """, FindingSchemas.AddRecordProperties);

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "$defs": {
            "givenName": { "type": "string", "enum": ["same", "near"], "description": "same: the first given name agrees (including initials and nicknames); else near." },
            "contradictions": {
              "type": "array",
              "description": "Where the tree conflicts with the record, one per field.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "field": { "type": "string", "enum": ["sex", "birthYear", "deathYear", "eventYear", "birthPlace", "spouse", "parent", "recordPerson", "recordDeathYear", "aliveAfter", "minAge", "estimatedBirth"] },
                  "record": { "type": "string", "description": "The record's value." },
                  "tree": { "type": "string", "description": "The tree's value." }
                },
                "required": ["field", "record", "tree"]
              }
            }
          },
          "properties": {
            "persons": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "index": { "type": "integer", "description": "Index into the request's persons." },
                  "role": { "type": ["string", "null"] },
                  "name": { "type": "string" },
                  "verdict": { "type": "string", "enum": ["single", "weak", "candidates", "none"], "description": "single: confident. weak: a lead with no support beyond the name; not confident. candidates. none: no name scores 70." },
                  "bound": { "type": "boolean", "description": "True when the record bound this person by xref; confidentMatchXref is then that xref." },
                  "anchoredBy": { "type": ["string", "null"], "description": "The bound person this one was resolved through, as their only matching relative; else null." },
                  "confidentMatchXref": { "type": ["string", "null"] },
                  "confidentMatchScore": { "type": ["number", "null"] },
                  "runnerUpXref": { "type": ["string", "null"], "description": "The second-ranked candidate, kept even when maxCandidates drops it." },
                  "runnerUpScore": { "type": ["number", "null"] },
                  "candidatesOmitted": { "type": "integer", "minimum": 0, "description": "Viable candidates left out by maxCandidates." },
                  "candidates": {
                    "type": "array",
                    "description": "Viable candidates, best first, at most maxCandidates. Compact rows carry lifespan instead of born, died and subscores.",
                    "items": {
                      "type": "object",
                      "properties": {
                        "xref": { "type": "string" },
                        "name": { "type": "string" },
                        "born": { "type": ["string", "null"] },
                        "died": { "type": ["string", "null"] },
                        "lifespan": { "type": ["string", "null"], "description": "Compact only: birth-death years, ? for an unknown end." },
                        "score": { "type": "number", "description": "Composite 0-100 over the available subscores." },
                        "subscores": {
                          "type": "object",
                          "properties": {
                            "name": { "type": "number" },
                            "lifespan": { "type": ["number", "null"] },
                            "kinOverlap": { "type": ["number", "null"] },
                            "place": { "type": ["number", "null"] }
                          },
                          "required": ["name", "lifespan", "kinOverlap", "place"]
                        },
                        "matchedKin": {
                          "type": "array",
                          "items": {
                            "type": "object",
                            "properties": {
                              "relation": { "type": "string" },
                              "recordName": { "type": "string" },
                              "treeXref": { "type": "string" },
                              "treeName": { "type": "string" }
                            },
                            "required": ["relation", "recordName", "treeXref", "treeName"]
                          }
                        },
                        "contradictions": { "$ref": "#/$defs/contradictions" },
                        "givenName": { "$ref": "#/$defs/givenName" },
                        "anchors": {
                          "type": "array",
                          "description": "Anchors from matchedKin: A1 per matched relative, A2 for two or more, A3 for a spouse agreeing by name only.",
                          "items": {
                            "type": "object",
                            "additionalProperties": false,
                            "properties": {
                              "class": { "type": "string", "enum": ["A1", "A2", "A3"] },
                              "text": { "type": "string" }
                            },
                            "required": ["class", "text"]
                          }
                        }
                      },
                      "required": ["xref", "name", "score", "matchedKin", "contradictions", "anchors", "givenName"]
                    }
                  },
                  "sameNameSurvey": {
                    "type": "array",
                    "description": "Every same-name person considered, with why each non-leader was excluded.",
                    "items": {
                      "type": "object",
                      "properties": {
                        "xref": { "type": "string" },
                        "name": { "type": "string" },
                        "born": { "type": ["string", "null"] },
                        "died": { "type": ["string", "null"] },
                        "outcome": { "type": "string", "enum": ["leading", "candidate", "excluded"] },
                        "reason": { "type": ["string", "null"], "description": "Why this person is not the match. Null for the leading candidate unless the tree does not hold it as a bound or anchored person's relative of the stated kind." },
                        "contradictions": { "$ref": "#/$defs/contradictions" },
                        "givenName": { "$ref": "#/$defs/givenName" },
                        "kinOfMatch": { "type": ["string", "null"], "enum": ["parent", "child", "sibling", "grandparent", "grandchild", "uncle or aunt", "nephew or niece", "first cousin", null], "description": "Relationship to the chosen match, or null." },
                        "yearsFromEvent": { "type": ["integer", "null"], "description": "Years separating the record's and tree's ranges on a death or event year contradiction; else null." },
                        "lifespan": { "type": ["string", "null"], "description": "Birth-death years, ? for an unknown end." }
                      },
                      "required": ["xref", "name", "reason", "contradictions", "givenName", "kinOfMatch", "yearsFromEvent", "lifespan"]
                    }
                  },
                  "potentialNewPerson": { "type": "boolean", "description": "True when no tree person remains viable." },
                  "possibleDuplicates": {
                    "type": "array",
                    "description": "Near-miss names a potential new person might duplicate.",
                    "items": {
                      "type": "object",
                      "properties": {
                        "xref": { "type": "string" },
                        "name": { "type": "string" },
                        "reason": { "type": "string" },
                        "score": { "type": "number" }
                      },
                      "required": ["xref", "name", "reason", "score"]
                    }
                  }
                },
                "required": ["index", "role", "name", "verdict", "confidentMatchXref", "confidentMatchScore", "runnerUpXref", "runnerUpScore", "candidates", "candidatesOmitted", "sameNameSurvey", "potentialNewPerson", "possibleDuplicates"]
              }
            }
          },
          "required": ["persons"]
        }
        """;

    readonly DocumentSession _session;
    readonly ToolGate _gate;
    readonly RecordMatcher _recordMatcher;
    readonly ToolPaths _paths;

    public MatchRecordTool(DocumentSession session, ToolGate gate, NicknameDirectory nicknames)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _paths = new ToolPaths(session.DocumentPath);
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        ArgumentNullException.ThrowIfNull(nicknames);
        _recordMatcher = new RecordMatcher(nicknames);
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    // Arguments arrive as raw JsonElements so a wrong shape is reported by
    // field name in MatchRecordRequestReader rather than failing inside the
    // SDK binder.
    Task<CallToolResult> InvokeAsync(
        JsonElement? persons = null, JsonElement? relationships = null, JsonElement? @event = null,
        JsonElement? focus = null, JsonElement? maxCandidates = null, JsonElement? compact = null,
        JsonElement? findingPath = null, CancellationToken cancellationToken = default)
        => HandleAsync(
            new MatchRecordArguments(persons ?? default, relationships ?? default, @event ?? default, focus ?? default)
            {
                MaxCandidates = maxCandidates ?? default, Compact = compact ?? default, FindingPath = findingPath ?? default,
            },
            cancellationToken);

    public Task<CallToolResult> HandleAsync(
        JsonElement persons, JsonElement relationships, JsonElement recordEvent, JsonElement focus,
        CancellationToken cancellationToken) =>
        HandleAsync(new MatchRecordArguments(persons, relationships, recordEvent, focus), cancellationToken);

    public Task<CallToolResult> HandleAsync(
        JsonElement persons, JsonElement relationships, JsonElement recordEvent, JsonElement focus,
        JsonElement maxCandidates, JsonElement compact, CancellationToken cancellationToken) =>
        HandleAsync(
            new MatchRecordArguments(persons, relationships, recordEvent, focus) { MaxCandidates = maxCandidates, Compact = compact },
            cancellationToken);

    public Task<CallToolResult> HandleAsync(MatchRecordArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, ct => ExecuteAsync(arguments, ct), cancellationToken);

    async Task<CallToolResult> ExecuteAsync(MatchRecordArguments arguments, CancellationToken cancellationToken)
    {
        if (!TryResolveRecord(arguments, out var described, out string? error))
            return CallToolResults.Error(error!);
        if (!MatchRecordRequestReader.TryRead(described.Persons, described.Relationships, described.Event, arguments.Focus, out var record, out error))
            return CallToolResults.Error(error!);
        if (!MatchRecordRequestReader.TryReadView(arguments.MaxCandidates, arguments.Compact, out var view, out error))
            return CallToolResults.Error(error!);

        var snapshot = await _session.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (UnknownBinding(record!, snapshot) is { } unknown) return CallToolResults.Error(unknown);
        var result = _recordMatcher.Match(snapshot.MatchIndex, record!);
        return CallToolResults.Success(view!.Present(result), CallToolResults.JsonOptions);
    }

    // The record is given inline, or read from the record slot of a finding file.
    bool TryResolveRecord(MatchRecordArguments arguments, out MatchRecordArguments described, out string? error)
    {
        described = arguments;
        if (!ToolArguments.TryReadOptionalString(arguments.FindingPath, "findingPath", out string? path, out error)) return false;
        if (path is null) return true;
        if (!IsAbsent(arguments.Persons) || !IsAbsent(arguments.Relationships) || !IsAbsent(arguments.Event))
        {
            error = "give findingPath, or persons, relationships and event, not both.";
            return false;
        }
        if (!_paths.TryRead(path, "findingPath", out string fullPath, out error)) return false;

        var file = FindingFileReader.ReadPath(fullPath);
        if (file.Errors.Count > 0)
        {
            error = string.Join(" ", file.Errors);
            return false;
        }
        if (file.Record is not { } slot)
        {
            error = $"{file.Name} has no record.";
            return false;
        }
        described = arguments with { Persons = Member(slot, "persons"), Relationships = Member(slot, "relationships"), Event = Member(slot, "event") };
        return true;
    }

    static string? UnknownBinding(RecordDescription record, DocumentSnapshot snapshot) =>
        record.Persons.Select((person, index) => (person.Xref, index))
            .Where(p => p.Xref is not null && !snapshot.Model.Individuals.ContainsKey(p.Xref))
            .Select(p => $"persons[{p.index}].xref {p.Xref} is not a person in the document.")
            .FirstOrDefault();

    static JsonElement Member(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value : default;

    static bool IsAbsent(JsonElement element) => element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null;
}

/// <summary>match_record's raw arguments: the record inline (persons, relationships, event), or a finding file holding it.</summary>
public sealed record MatchRecordArguments(JsonElement Persons, JsonElement Relationships, JsonElement Event, JsonElement Focus)
{
    public JsonElement MaxCandidates { get; init; }
    public JsonElement Compact { get; init; }
    public JsonElement FindingPath { get; init; }
}
