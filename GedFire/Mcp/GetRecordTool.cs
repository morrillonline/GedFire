using System.Text.Json;
using GedCore;
using GedCore.Apply;
using GedFire.Gen;
using GedFire.Match;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The get_record MCP tool. Declares the tool's metadata and schemas; trims
// and validates xref; obtains the snapshot from DocumentSession; looks the
// xref up across Individuals/Families/Sources and maps whichever resolves.
// No matching or scoring logic — there is none to have, only a dictionary
// lookup.
// ---------------------------------------------------------------------------

public sealed class GetRecordTool
{
    public const string ToolName = "get_record";

    public const string Title = "Get Record";

    public const string Description =
        "Return everything recorded about one person, family or source by xref: facts, citations, notes, media and " +
        "related xrefs. Use an xref this server returned. For a family, register: true also writes its Register-style" +
        " sketch to an HTML file.";

    public const string InputSchemaJson = """
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "xref": {
              "type": "string",
              "pattern": "^@[^@]+@$",
              "minLength": 3,
              "description": "A local xref returned by this server, e.g. \"@I00006@\", \"@F00012@\", or \"@S00042@\". Not a value the user would know to type themselves."
            },
            "includeSources": {
              "type": "boolean",
              "default": false,
              "description": "Add the full record of each source cited, once."
            },
            "handles": {
              "type": "boolean",
              "default": false,
              "description": "Person or family: list a handle for each fact, citation and note, to give as a changeset op's \"at\"."
            },
            "register": {
              "type": "boolean",
              "default": false,
              "description": "Family only: also write its Register sketch as a self-contained HTML file; the path is returned in registerWrittenTo."
            },
            "registerPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "With register: the .html file to write, inside the GEDCOM's folder; an existing one needs overwrite."
            },
            "registerSubject": {
              "type": "string",
              "pattern": "^@[^@]+@$",
              "description": "Only with register: the xref of the family's husband or wife whose sketch it is. Default: the person the family's page is about, the husband, else the wife."
            },
            "overwrite": {
              "type": "boolean",
              "description": "Only with registerPath: replace an existing file there. Default false."
            }
          },
          "required": ["xref"]
        }
        """;

    public const string OutputSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "oneOf": [
            { "$ref": "#/$defs/PersonRecord" },
            { "$ref": "#/$defs/FamilyRecord" },
            { "$ref": "#/$defs/SourceRecord" },
            { "$ref": "#/$defs/NotFoundRecord" }
          ],
          "$defs": {
            "EventDetail": {
              "type": ["object", "null"],
              "additionalProperties": false,
              "properties": {
                "date": { "type": ["string", "null"] },
                "year": { "type": ["integer", "null"] },
                "qualifier": { "type": ["string", "null"] },
                "place": { "type": ["string", "null"] },
                "citations": { "type": "array", "items": { "$ref": "#/$defs/CitationDetail" } },
                "media": { "type": "array", "items": { "$ref": "#/$defs/MediaDetail" } },
                "value": { "type": "string", "description": "The fact's text, such as an occupation; omitted when none." },
                "details": { "type": "array", "items": { "$ref": "#/$defs/FactSubstructure" } }
              },
              "required": ["date", "year", "qualifier", "place", "citations", "media"]
            },
            "OtherEventDetail": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "tag": { "type": "string" },
                "date": { "type": ["string", "null"] },
                "year": { "type": ["integer", "null"] },
                "qualifier": { "type": ["string", "null"] },
                "place": { "type": ["string", "null"] },
                "citations": { "type": "array", "items": { "$ref": "#/$defs/CitationDetail" } },
                "media": { "type": "array", "items": { "$ref": "#/$defs/MediaDetail" } },
                "value": { "type": "string" },
                "details": { "type": "array", "items": { "$ref": "#/$defs/FactSubstructure" } }
              },
              "required": ["tag", "date", "year", "qualifier", "place", "citations", "media"]
            },
            "FactSubstructure": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "tag": { "type": "string", "description": "TYPE, AGE, CAUS, AGNC, RELI, ADDR, NOTE, or HUSB/WIFE for a partner's age." },
                "value": { "type": "string" }
              },
              "required": ["tag", "value"]
            },
            "NameDetail": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "name": { "type": "string" },
                "type": { "type": ["string", "null"], "description": "The name's TYPE, such as AKA or MARRIED." },
                "citations": { "type": "array", "items": { "$ref": "#/$defs/CitationDetail" } },
                "notes": { "type": "array", "items": { "$ref": "#/$defs/NoteDetail" } }
              },
              "required": ["name", "type", "citations", "notes"]
            },
            "NoteDetail": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "text": { "type": "string" },
                "mime": { "type": ["string", "null"] },
                "citations": { "type": "array", "items": { "$ref": "#/$defs/CitationDetail" } }
              },
              "required": ["text", "mime", "citations"]
            },
            "CitationDetail": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "kind": { "enum": ["citation", "inlineNote", "personalNote", "commentary"], "description": "citation, inlineNote, personalNote (cites nothing) or commentary (author's comment; never evidence)." },
                "source": { "type": ["string", "null"], "description": "The cited source's xref; null for an inline note that names no source, and for commentary." },
                "page": { "type": ["string", "null"] },
                "dataText": { "type": ["string", "null"], "description": "The quoted or transcribed text recorded with the citation." },
                "quay": { "type": ["integer", "null"], "minimum": 0, "maximum": 3, "description": "Citation quality, 0 (unreliable) through 3 (direct evidence)." },
                "commentary": { "type": ["string", "null"], "description": "The author's comment on the citation (its NOTE), printed after the source in the footnote." },
                "url": { "type": ["string", "null"], "description": "The web address the citation links." },
                "urlTitle": { "type": ["string", "null"] }
              },
              "required": ["kind", "source", "page", "dataText", "quay", "commentary", "url", "urlTitle"]
            },
            "MediaFile": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "path": { "type": "string" },
                "mediaType": { "type": "string" },
                "medium": { "type": ["string", "null"] },
                "title": { "type": ["string", "null"] },
                "resolved": { "type": "boolean" }
              },
              "required": ["path", "mediaType", "medium", "title", "resolved"]
            },
            "Crop": {
              "type": ["object", "null"],
              "additionalProperties": false,
              "properties": {
                "top": { "type": ["integer", "null"] },
                "left": { "type": ["integer", "null"] },
                "height": { "type": ["integer", "null"] },
                "width": { "type": ["integer", "null"] }
              },
              "required": ["top", "left", "height", "width"]
            },
            "MediaDetail": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "xref": { "type": "string", "pattern": "^@[^@]+@$" },
                "title": { "type": ["string", "null"] },
                "crop": { "$ref": "#/$defs/Crop" },
                "files": { "type": "array", "items": { "$ref": "#/$defs/MediaFile" } }
              },
              "required": ["xref", "title", "crop", "files"]
            },
            "ChildIdentity": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "xref": { "type": "string", "pattern": "^@[^@]+@$" },
                "name": { "type": "string" },
                "birthYear": { "type": ["integer", "null"] }
              },
              "required": ["xref", "name", "birthYear"]
            },
            "ParentFamilyReference": {
              "type": ["object", "null"],
              "additionalProperties": false,
              "properties": {
                "xref": { "type": "string", "pattern": "^@[^@]+@$" },
                "fatherName": { "type": ["string", "null"] },
                "motherName": { "type": ["string", "null"] }
              },
              "required": ["xref", "fatherName", "motherName"]
            },
            "SpouseFamilyDetail": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "xref": { "type": "string", "pattern": "^@[^@]+@$" },
                "spouseName": { "type": ["string", "null"] },
                "marriage": { "$ref": "#/$defs/EventDetail" },
                "children": { "type": "array", "items": { "$ref": "#/$defs/ChildIdentity" } }
              },
              "required": ["xref", "spouseName", "marriage", "children"]
            },
            "SpouseReference": {
              "type": ["object", "null"],
              "additionalProperties": false,
              "properties": {
                "xref": { "type": "string", "pattern": "^@[^@]+@$" },
                "name": { "type": "string" }
              },
              "required": ["xref", "name"]
            },
            "PersonRecord": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "recordType": { "const": "person" },
                "xref": { "type": "string", "pattern": "^@[^@]+@$" },
                "name": { "type": "string" },
                "title": { "type": ["string", "null"] },
                "sex": { "type": ["string", "null"], "enum": ["M", "F", "X", null], "description": "M, F, or X (recorded as not only male or only female). Null when the file records U (cannot be determined), another value, or no sex." },
                "birth": { "$ref": "#/$defs/EventDetail" },
                "death": { "$ref": "#/$defs/EventDetail" },
                "approximateDeath": { "$ref": "#/$defs/EventDetail", "description": "Only for a person with a burial and no death: the burial, which dates the death to within days. death stays null." },
                "will": { "$ref": "#/$defs/EventDetail" },
                "probate": { "$ref": "#/$defs/EventDetail" },
                "census": { "type": "array", "items": { "$ref": "#/$defs/EventDetail" } },
                "otherEvents": {
                  "type": "array",
                  "description": "Every other fact and attribute in file order (BURI, OCCU, a second BIRT, ...).",
                  "items": { "$ref": "#/$defs/OtherEventDetail" }
                },
                "otherNames": { "type": "array", "items": { "$ref": "#/$defs/NameDetail" }, "description": "Names after the preferred one; omitted when none." },
                "citations": { "type": "array", "items": { "$ref": "#/$defs/CitationDetail" }, "description": "Citations on the person record itself; omitted when none." },
                "nameCitations": { "type": "array", "items": { "$ref": "#/$defs/CitationDetail" } },
                "notes": { "type": "array", "items": { "$ref": "#/$defs/NoteDetail" } },
                "restriction": { "type": ["string", "null"] },
                "media": { "type": "array", "items": { "$ref": "#/$defs/MediaDetail" } },
                "familyAsChild": { "$ref": "#/$defs/ParentFamilyReference" },
                "familiesAsSpouse": { "type": "array", "items": { "$ref": "#/$defs/SpouseFamilyDetail" } },
                "sources": { "type": "array", "items": { "$ref": "#/$defs/SourceRecord" }, "description": "Only with includeSources." },
                "handles": { "type": "array", "items": { "$ref": "#/$defs/HeldItem" }, "description": "Only with handles." }
              },
              "required": [
                "recordType", "xref", "name", "title", "sex", "birth", "death", "will",
                "probate", "census", "otherEvents", "nameCitations", "notes", "restriction", "media",
                "familyAsChild", "familiesAsSpouse"
              ]
            },
            "FamilyRecord": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "recordType": { "const": "family" },
                "xref": { "type": "string", "pattern": "^@[^@]+@$" },
                "husband": { "$ref": "#/$defs/SpouseReference" },
                "wife": { "$ref": "#/$defs/SpouseReference" },
                "marriage": { "$ref": "#/$defs/EventDetail" },
                "citations": {
                  "type": "array",
                  "description": "Citations attached to the family record itself (relationship provenance), apart from the marriage event's own.",
                  "items": { "$ref": "#/$defs/CitationDetail" }
                },
                "children": { "type": "array", "items": { "$ref": "#/$defs/ChildIdentity" } },
                "media": { "type": "array", "items": { "$ref": "#/$defs/MediaDetail" } },
                "sources": { "type": "array", "items": { "$ref": "#/$defs/SourceRecord" }, "description": "Only with includeSources." },
                "handles": { "type": "array", "items": { "$ref": "#/$defs/HeldItem" }, "description": "Only with handles." },
                "otherEvents": { "type": "array", "items": { "$ref": "#/$defs/OtherEventDetail" }, "description": "Every fact but the marriage, in file order (DIV, NCHI, ...)." },
                "notes": { "type": "array", "items": { "$ref": "#/$defs/NoteDetail" } },
                "registerWrittenTo": { "type": "string", "description": "Only with register: the full path of the Register document written." }
              },
              "required": ["recordType", "xref", "husband", "wife", "marriage", "citations", "children", "media", "otherEvents", "notes"]
            },
            "HeldItem": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "handle": { "type": "string" },
                "item": { "type": "string", "description": "The fact, citation or note the handle names." }
              },
              "required": ["handle", "item"]
            },
            "SourceRecord": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "recordType": { "const": "source" },
                "xref": { "type": "string", "pattern": "^@[^@]+@$" },
                "author": { "type": ["string", "null"] },
                "title": { "type": ["string", "null"] },
                "publication": { "type": ["string", "null"] },
                "note": { "type": ["string", "null"] },
                "citedBy": {
                  "type": "array",
                  "description": "Only on a direct lookup of the source: each structure that cites it.",
                  "items": {
                    "type": "object",
                    "additionalProperties": false,
                    "properties": {
                      "xref": { "type": "string", "pattern": "^@[^@]+@$" },
                      "recordType": { "enum": ["person", "family", "media", "note", "other"] },
                      "field": { "enum": ["name", "birth", "death", "will", "probate", "census", "attribute", "otherEvent", "personCitation", "note", "marriage", "familyCitation", "familyEvent", "other"] },
                      "tag": { "type": "string", "description": "The GEDCOM tag of the structure, such as OCCU." }
                    },
                    "required": ["xref", "recordType", "field", "tag"]
                  }
                }
              },
              "required": ["recordType", "xref", "author", "title", "publication", "note"]
            },
            "NotFoundRecord": {
              "type": "object",
              "additionalProperties": false,
              "properties": {
                "recordType": { "const": "not_found" },
                "xref": { "type": "string" }
              },
              "required": ["recordType", "xref"]
            }
          }
        }
        """;

    readonly DocumentSession _session;
    readonly ToolGate _gate;
    readonly RecordMapper _mapper;
    readonly ToolPaths _paths;

    public GetRecordTool(DocumentSession session, ToolGate gate, string mediaDir)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _mapper = new RecordMapper(mediaDir);
        _paths = new ToolPaths(session.DocumentPath);
    }

    /// <summary>
    /// Build the SDK's McpServerTool for this instance, then overwrite the
    /// advertised description/schemas/annotations with this class's
    /// hand-written, doc-verbatim constants — see FindPersonTool.ToMcpServerTool
    /// for why (the SDK's reflection-derived schema is not the contract).
    /// </summary>
    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.ReadOnlyIdempotent);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    // The delegate McpServerTool.Create binds arguments to and invokes.
    // Optional arguments arrive as raw JsonElements so a wrong type is reported
    // by name instead of failing inside the SDK binder.
    Task<CallToolResult> InvokeAsync(
        string xref, JsonElement? includeSources = null, JsonElement? register = null, JsonElement? registerPath = null,
        JsonElement? registerSubject = null, JsonElement? overwrite = null, JsonElement? handles = null,
        CancellationToken cancellationToken = default) =>
        HandleAsync(
            new GetRecordArguments(xref)
            {
                IncludeSources = includeSources ?? default, Register = register ?? default, RegisterPath = registerPath ?? default,
                RegisterSubject = registerSubject ?? default, Overwrite = overwrite ?? default, Handles = handles ?? default,
            },
            cancellationToken);

    /// <summary>
    /// The tool's actual behavior, reachable directly without any MCP
    /// protocol machinery: admission through ToolGate, then the work itself.
    /// Never throws: every failure becomes an isError CallToolResult, the
    /// same last-chance-handler pattern as FindPersonTool.HandleAsync.
    /// </summary>
    public Task<CallToolResult> HandleAsync(string xref, CancellationToken cancellationToken, bool includeSources = false) =>
        GatedToolRunner.RunAsync(_gate, ct => ExecuteAsync(xref, includeSources, false, null, ct), cancellationToken);

    public Task<CallToolResult> HandleAsync(GetRecordArguments arguments, CancellationToken cancellationToken)
    {
        if (!ToolArguments.TryReadOptionalBool(arguments.IncludeSources, "includeSources", out bool include, out string? error)
            || !ToolArguments.TryReadOptionalBool(arguments.Handles, "handles", out bool handles, out error)
            || !RegisterArgument.TryRead(arguments.Register, arguments.RegisterPath, arguments.RegisterSubject, arguments.Overwrite, _paths,
                out var register, out error))
            return Task.FromResult(CallToolResults.Error(error!));
        return GatedToolRunner.RunAsync(_gate, ct => ExecuteAsync(arguments.Xref, include, handles, register, ct), cancellationToken);
    }

    async Task<CallToolResult> ExecuteAsync(
        string xref, bool includeSources, bool handles, RegisterRequest? register, CancellationToken cancellationToken)
    {
        string trimmed = (xref ?? "").Trim();
        if (trimmed.Length == 0)
            return CallToolResults.Error("xref must not be blank.");

        var snapshot = await _session.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        object result = _mapper.Map(snapshot.Model, trimmed, includeSources);
        if (handles) result = RecordMapper.WithHandles(result, snapshot.Model);
        if (register is null) return CallToolResults.Success(result, CallToolResults.JsonOptions);

        if (!TryFindSketch(snapshot.Model, trimmed, register.Subject, out var family, out var subject, out string? error)
            || RegisterArgument.TryWrite(register, _session.DocumentPath, family!, subject!, out error) is not { } written)
            return CallToolResults.Error(error!);
        var record = JsonSerializer.SerializeToNode(result, result.GetType(), CallToolResults.JsonOptions)!.AsObject();
        record["registerWrittenTo"] = written;
        return CallToolResults.Success(record, CallToolResults.JsonOptions);
    }

    // The family a Register document is written for, and the spouse whose sketch it is.
    static bool TryFindSketch(
        GedModel model, string xref, string? subjectXref, out GedFamily? family, out GedIndividual? subject, out string? error)
    {
        subject = null;
        error = null;
        if (!model.Families.TryGetValue(xref, out family))
        {
            error = model.Individuals.ContainsKey(xref)
                ? $"{RegisterArgument.Name}: true needs a family xref, and {xref} is a person; pass one of the families this tool lists in its familiesAsSpouse."
                : model.Sources.ContainsKey(xref)
                    ? $"{RegisterArgument.Name}: true needs a family xref, and {xref} is a source."
                    : $"{RegisterArgument.Name}: true needs a family xref, and {xref} is not a record in this document.";
            return false;
        }

        var spouses = new[] { family.Husband, family.Wife }.OfType<GedIndividual>().ToList();
        subject = subjectXref is null ? RegisterDocument.Anchor(family) : spouses.FirstOrDefault(s => s.Xref == subjectXref);
        if (subject is null)
            error = spouses.Count == 0
                ? $"{xref} records no husband or wife, so it has no Register sketch."
                : $"{RegisterArgument.SubjectName} {subjectXref} is not a spouse in {xref}; give {string.Join(" or ", spouses.Select(s => s.Xref))}.";
        return error is null;
    }
}

/// <summary>get_record's arguments.</summary>
public sealed record GetRecordArguments(string Xref)
{
    public JsonElement IncludeSources { get; init; }
    public JsonElement Register { get; init; }
    public JsonElement RegisterPath { get; init; }
    public JsonElement RegisterSubject { get; init; }
    public JsonElement Overwrite { get; init; }
    public JsonElement Handles { get; init; }
}
