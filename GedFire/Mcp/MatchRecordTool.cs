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
        "Score a whole historical record — a census household, an obituary's survivors, a probate's heirs — " +
        "against this server's GEDCOM in one call, instead of one find_person per name. Describe the record's " +
        "persons, the relationships the record itself states among them (by index), and the record's own " +
        "event date and place. For each record person (or just the focus person), tree candidates are found " +
        "by name with find_person's tolerance for spelling and nicknames, then scored on how well each " +
        "candidate's own family subgraph matches the record's: spouse, children, parents, siblings, birth " +
        "year, lifespan against the event date, and place. Returns per person: ranked candidates with a " +
        "composite score and name/lifespan/kinOverlap/place subscores, a closed sameNameSurvey naming every " +
        "same-name person considered with an exclusion reason for each non-leader (died before the event, " +
        "wrong spouse, wrong parents, impossible age, or simply outscored — nobody is silently dropped), and " +
        "a verdict of single (a lone viable candidate, or a composite score of at least 90 with a lead of at least 10, " +
        "supported by lifespan, place or kin overlap and not ruled out as a bound person's relative), weak (that lead " +
        "rests on the name alone, or on someone the tree does not hold as the bound person's relative of the stated kind), " +
        "candidates, or none (no candidate's name reaches the name floor of 70; a blank or Unknown given name scores the " +
        "surname alone, capped at 60). A candidate who is not a bound or anchored person's tree relative of the kind the " +
        "record states carries that reason in the survey, e.g. not the father of @I1@ (name) in the tree. A record " +
        "person matching no tree person comes back with potentialNewPerson true and any near-miss " +
        "possibleDuplicates, never force-matched to the nearest name. Deterministic: the same input always " +
        "returns the same result. maxCandidates (default 5) caps candidates per person and candidatesOmitted counts " +
        "the rest; compact returns candidates as {xref, name, lifespan, score, matchedKin, contradictions, anchors, givenName} and survey rows as " +
                "{xref, name, reason, contradictions, givenName, kinOfMatch, yearsFromEvent, lifespan}. The verdict and runner-up are decided before either applies, and the survey is never capped. " +
        "Instead of giving persons, relationships and event, findingPath reads them from a finding file's record slot; " +
        "the file must be a valid finding file. A record person with an xref is already bound to that tree person: it is " +
        "reported as single on that xref with bound true, its same-name survey still lists the others, and the binding " +
        "anchors the kin scoring of the record's other people. A person the record relates to a bound person is " +
        "resolved to that person's only tree relative of the stated kind whose given name agrees, whatever surname the " +
        "record uses (a wife under her married name), and reported as single with anchoredBy naming the bound person. " +
        "Every candidate and survey row carries contradictions: each fact of its tree record that conflicts with what the record " +
        "states (sex; a birth year more than 2 years from the stated or age-computed one; a death before the event, unless the " +
        "record shows the person deceased; a birth after the event or over 120 years before it; a birth place neither containing " +
        "the other; a recorded spouse or parent none of whom matches the stated one; another person of the same record already " +
        "matched to this tree person; a death more than 2 years from the stated deathYear; a fact showing him alive more than a " +
        "year after a deceased person's death; a birth too recent for the stated minAge; or, with no birth, a birth estimated from " +
        "his family's dates after the event or over 120 years before it), each as {field, record, tree}, so an exclusion can be " +
        "copied as it stands. Every candidate and survey row also carries givenName: same when it bears the record person's first " +
        "given name (folded, an initial, a shortened prefix or a documented nickname), else near. Survey rows also carry " +
        "kinOfMatch, the row's relationship to the person's chosen match (parent, child, sibling, grandparent, grandchild, uncle " +
        "or aunt, nephew or niece, first cousin), yearsFromEvent, the years a deathYear or eventYear contradiction measures, and " +
        "lifespan. " +
        "Every candidate also carries anchors {class, text}: A1 for each stated relative matched to the very tree relative " +
        "the candidate has, A2 when two or more are, and A3 for a stated spouse who agrees in name with the candidate's " +
        "spouse but was matched to no one. Neither field decides the match; the caller does.";

    public static readonly string InputSchemaJson = SchemaComposer.Compose("""
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "findingPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "Path to a finding file whose \"record\" slot holds persons, relationships and event, so a stored record is re-matched without reassembly. Give findingPath or persons, not both; focus, maxCandidates and compact still apply."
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
              "description": "Return candidates as {xref, name, lifespan, score, matchedKin, contradictions, anchors, givenName} without subscores, and sameNameSurvey rows as {xref, name, reason, contradictions, givenName, kinOfMatch, yearsFromEvent, lifespan}."
            }
          }
        }
        """, FindingSchemas.AddRecordProperties);

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "$defs": {
            "givenName": { "type": "string", "enum": ["same", "near"], "description": "same when the tree person's first given name and the record person's are equal once case and punctuation are folded, one is an initial or a shortened prefix of the other, or they are documented nicknames of one another; near otherwise. Kept under compact." },
            "contradictions": {
              "type": "array",
              "description": "Each fact of this person's tree record that conflicts with what the record states, at most one per field, in the order sex, birthYear, deathYear, eventYear, birthPlace, spouse, parent, recordPerson, recordDeathYear, aliveAfter, minAge, estimatedBirth. A field is compared only when the record and the tree both hold it. deathYear is not reported for a deceased record person (deceased true, or a deathYear); aliveAfter only when recordDeathYear is not; minAge only when eventYear is not. Empty when nothing conflicts. Kept under compact.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "field": { "type": "string", "enum": ["sex", "birthYear", "deathYear", "eventYear", "birthPlace", "spouse", "parent", "recordPerson", "recordDeathYear", "aliveAfter", "minAge", "estimatedBirth"] },
                  "record": { "type": "string", "description": "The record's side: M or F; a year range as text (1850, 1849-1851, -1850, 1850-), the event's for deathYear, eventYear and estimatedBirth; the stated birth place; the stated spouse's or parent's name; for recordPerson the other record person's name, then its role in brackets; the stated deathYear for recordDeathYear; for aliveAfter the last year the person can have died (the deathYear, else the event's latest year); the minAge." },
                  "tree": { "type": "string", "description": "The tree's side in the same form: SEX; the BIRT year range (for birthYear, eventYear and minAge); the DEAT, else BURI, range for deathYear and recordDeathYear; the BIRT place; every recorded spouse, or parent father first, by display name, joined with \"; \"; the display name for recordPerson; for aliveAfter a tag and year range, the dated death (DEAT 1788), else the latest-beginning of his own events, marriages (MARR 1728) and children's births (child BIRT 1829); for estimatedBirth the estimated birth range and the word estimated (1753-1810 estimated)." }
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
                  "verdict": { "type": "string", "enum": ["single", "weak", "candidates", "none"], "description": "single means a lone viable candidate, or a composite score of at least 90 leading the runner-up by at least 10, that a lifespan, place or kinOverlap subscore above 0 supports and that is not ruled out as a bound or anchored person's relative; or a person the record binds by xref; or a bound person's only matching tree relative of the stated kind. weak is such a lead without that support: confidentMatchXref is null and the candidates are listed. none means no viable candidate, or none whose name subscore reaches 70." },
                  "bound": { "type": "boolean", "description": "True when the record bound this person by xref; confidentMatchXref is then that xref." },
                  "anchoredBy": { "type": ["string", "null"], "description": "The xref of the bound record person whose only matching tree relative of the stated kind (given name agreeing, surname not compared) this person was resolved to; null otherwise." },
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
                          "description": "What the record states that ties this candidate to people already identified, read from matchedKin: A1 for each stated relative matched to the very tree relative the candidate has, then one A2 when there are two or more, then A3 for each stated spouse who agrees in name with the candidate's spouse but was matched to no one. Never A4. Kept under compact.",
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
                    "description": "Every same-name person considered; each non-leader carries its exclusion reason. Never capped; compact rows are {xref, name, reason, contradictions, givenName, kinOfMatch, yearsFromEvent, lifespan}.",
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
                        "kinOfMatch": { "type": ["string", "null"], "enum": ["parent", "child", "sibling", "grandparent", "grandchild", "uncle or aunt", "nephew or niece", "first cousin", null], "description": "This person's relationship to the record person's chosen match (bound, or single), read from the shortest chain of parent and child links: up to a parent or grandparent, then down. Null when there is no chosen match, the row is the match, or the shortest chain has another shape or is longer." },
                        "yearsFromEvent": { "type": ["integer", "null"], "description": "For a row with a deathYear or eventYear contradiction, the years between the two year ranges: the earliest year of the later range less the latest year of the earlier; the smaller when the row has both. Null otherwise, or when an end that would measure it is open." },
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
