using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using GedCore.Drafting;
using GedCore.Policy;
using GedCore.Validate.Evidence;
using GedFire.Schemas;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The draft_changeset MCP tool: compiles findings into a changeset in the op
// dialect so the mechanical parts (source reuse, one citation per source, page
// and grade, verbatim locators, QUAY ceilings) are written the same way every
// time. The author supplies the judgement: each fact's value and grade, and
// any note wording. Never touches the GEDCOM file; validate_changeset and
// apply_changeset remain the only tools that read or write a changeset's effect.
// ---------------------------------------------------------------------------

public sealed class DraftChangesetTool
{
    public const string ToolName = "draft_changeset";

    public const string Title = "Draft Changeset";

    public const string Description =
        "Compile findings into a changeset in the op dialect, so the mechanical parts are written the same way every " +
        "time: one source record per collection (an existing source with the same title and author is cited instead " +
                "of minted; titles match ignoring case and punctuation, and a trailing \" - <person name>\" is dropped, so " +
                "record-specific text belongs in the locator; source.ref names the existing source to cite when several share a title " +
                "and author, and is refused unless it is a source whose title and author agree), one citation per (source, page, grade) in each item, " +
                "quoting nothing of the record (the extract stays in the finding's entry of the findings table), the locator copied verbatim into the " +
        "citation page (a finding without a locator only adds, through citeOnly facts, to a held citation of its source that has no page); and a refusal, naming the field, for a QUAY the source and information " +
        "class cannot support, a target name that differs from the person's recorded name, or prose the server's " +
        "policy bans. It never writes a note of its own: a person's notes hold only their life story, as a Register-style report would show it. " +
        "You supply the judgement: each fact's record, tag, date, place (or a text value such as a NAME " +
        "change) and QUAY, and any note text. A repeatable tag (CENS, RESI, ...) is placed by date: a date no instance " +
        "the record holds has is added (\"mode\":\"add\", even on a record with none), a date one instance has updates it " +
        "by match (a bare year names a fuller date in that year), and a date several have is refused, naming them. " +
        "A spouse relation between two people who already share a family compiles onto that family instead of a new " +
        "one (a resolved decision says so); naming another existing family, or a couple who share several, is refused. " +
        "New people and families come from people " +
        "(placeholder xrefs) and relations (spouse, child, parent), compiled to the dialect's relationship ops with " +
        "the finding's citation. NAME facts may correct the target or people bound by existingPeople or relations; " +
        "a fact's record alone is not a binding. Surname changes require allowSurnameChange=true. A NAME correction " +
        "removes the previous name and its citations; it writes no note about them. Relations use " +
        "the finding's citation. A new parent, spouse or child is refused when the person it attaches to already has a " +
        "parent in that role, or a spouse or child of an agreeing name; the error names that relative's xref, to use in " +
        "place of the placeholder or to list in the relation's notDuplicateOf. A biography is given as notes beside the findings " +
        "(notes or notesPath), never inside a finding: each entry is one note on a person, with the author's text exactly as written " +
        "(never joined with another; a blank line starts another paragraph of the same note) and the findings that support it (cites, " +
        "at least one). replace, the start of a held note, rewrites that note in place, its text and cites given in full and its old " +
        "citations dropped; after, the start of a note held or written earlier, places the note directly after it, else it goes after " +
        "the person's other notes; withdraw (a reason) with match, the start of a held note, deletes the note and its citations. A start " +
        "must name exactly one note, or the draft is refused listing the notes it starts; the changeset carries each named note's exact " +
        "text. A withdrawal reaches every paragraph the biography area prints, wherever it is held: a note on the person or family, a " +
        "shared note they point to, a note under the person's name, or citation text on the name that prints as a paragraph (a NOCITATION " +
        "source's citation is deleted; a real source's citation loses only its text). Each paragraph the name still prints on a person " +
        "the notes are written for is reported as an also-prints decision. " +
        "A source that a replaced or withdrawn note's citations leave cited nowhere is deleted with them. A person's notes join the " +
        "item of their Biography card, else another item of theirs, else an item of their own. A fact may cite other findings too " +
        "(cites), keeping its own citation. A cite may name any finding, whatever its target: one of the draft, or one staged as " +
        "<id>.json beside a finding file or the notes file, which lends only its source and locator and is not drafted; a finding that " +
        "asserts nothing is only cited; a finding with purpose \"biography\" is refused unless a note entry cites it; " +
        "a dead end (purpose \"dead-end\", a search that found nothing) drafts nothing and adds one dead-end decision naming it, " +
        "and a fact, relation or note whose cites name a dead end is refused; " +
        "a fact may carry substructures, a replacedCitations disposition, citeOnly to cite a fact already held, " +
        "commentary (a sentence or two on its record's evidence, written on its citation and printed in the fact's footnote; " +
        "every cite, on a fact or a note, takes its own; evidence discussion belongs in commentary, a note holds the life story), " +
        "commentaryOnly with commentary to add only a comment citing no source (SOUR @VOID@) to a fact already held, with no quay, " +
        "replaceHeld (a reason) to write over the record's value, or withdraw (a reason) to delete it. A spouse, child or parent " +
        "relation takes cites and commentary the same way, on its family's citations, and commentaryOnly on a link the tree " +
        "already holds. Media are given as media entries (media or mediaPath), each drafted as one createOrUpdateMedia op in an " +
        "item of its own: a new object (a @New<token>@ xref, or none, with its files) or an existing one by xref, whose held files are " +
        "restated when files is omitted; attachTo links it to people and families; title sets its title; portrait true marks its " +
        "images MEDI _PORTRAIT, the one image the family page shows on the person's card, and false clears the mark (every other " +
        "media object prints in the biography section, a landscape image at its full width and a tall one narrower and centered). A record's date gives " +
        "way to a finding's date or bound that contradicts it only when uncited or every citation is graded below the finding; " +
        "a citation without a QUAY holds it. Otherwise the record's date is kept and an open decision names it, its citations " +
        "(source and page) and the finding's conflicting date, so you can write a conflict note or pass replaceHeld; a more " +
        "detailed place from the finding is still added beside it. Hard bounds " +
        "(BEF, AFT, BET) narrow one another into one range. " +
        "Findings aimed at the same target become one item. Returns the changeset, a " +
        "decisions list (what was reused, minted, kept, or left open for you), and errors; the changeset follows the " +
        "changeset contract (describe_schemas, changeset): it gives every citation in a " +
        "citations array (familyCitations on a relationship op), and declares each new person once in its item's people. " +
        "It also carries a " +
        "findings table (each finding's extract, source, classes, grades, search and identity argument, the search and argument carried unchanged; no GEDCOM line comes from either) and each op names the findings it rests on, " +
        "which is what draft_package presents; with outPath it also " +
        "writes the changeset to a new file, replacing an existing one only when overwrite is true. Findings may be " +
        "given inline or by inputPath, a file holding {\"findings\": [...]}, to re-draft a saved input without " +
        "passing it back, or by findingPaths, finding files (see describe_schemas, finding-file) whose \"draft\" entries are compiled " +
        "as one set. Pass reportPath to write the full result JSON to a file a script can read; the response is then " +
        "only a digest (per item its number, target and op count, plus the decisions counted by kind), unless verbose " +
        "is true. With outFolder in place of outPath it writes one changeset per person in one call: the findings are sorted by " +
        "draft.target.xref, each person's changeset goes to its own file, a note joins the changeset of the person it is on, and " +
        "changesets reports each file with its person, its difficulty (the highest argument.difficulty among its findings) and its " +
        "cards (the findings' target.card). There a finding that is not ready (validate_finding's readyToDraft is false) is set " +
        "aside as an open decision naming it and the rest are drafted, and a finding with purpose \"biography\" that no note cites " +
        "yet is an open decision (\"biography owed\"), not a refusal: its facts are drafted without the biography, briefs gives, for " +
        "each such person, what the biography findings record and the notes the tree already holds, and the same call with the " +
        "notes added owes nothing. With check: true each changeset drafted is also validated and checked as validate_changeset " +
        "(with cards or cardsPath, and studySurnames) and check_plausibility (with the findings drafted and cited) do it, and its " +
        "check reports whether it validates, each error, each card closed or left open, and each plausibility finding, so no " +
        "second call is needed; the two tools stay for the reviewer's re-check and for apply. Each changeset written also reports " +
        "the sha256 of its file and of the draft and argument of each finding it rests on, the values a review lock compares. Reads the " +
        "document for existing sources and names, writes nothing to it; without check, run validate_changeset on the result.";

    public static readonly string InputSchemaJson = SchemaComposer.Compose("""
        {
          "type": "object",
          "additionalProperties": false,
          "properties": {
            "findings": {
              "type": "array",
              "minItems": 1,
              "description": "The findings to compile; required unless inputPath, findingPaths, notes, notesPath, media or mediaPath is given. Unrecognized fields are rejected.",
              "items": {}
            },
            "inputPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "Path to a JSON file holding {\"findings\": [...]}, the same array as findings, so a saved input can be re-drafted without passing it back inline. Give findings or inputPath, not both."
            },
            "findingPaths": {
              "type": "array",
              "minItems": 1,
              "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
              "description": "Paths to finding files (gedfire schema finding-file). Each holds the finding's complete entry under \"draft\" (the same shape as one findings item); an optional \"argument\" object beside \"draft\" holds the finding's identity argument, which is carried unchanged into the changeset. The caller's own \"meta\" and the \"record\" slot are never compiled; any other top-level key, or a draft.id that differs from the file's name (<id>.json), is refused.               The entries are compiled as one set. A file with no draft or a non-empty draftGaps is reported by name instead of being compiled. A file whose verdict is unmatched is about nobody in the tree, so nothing is drafted from it. A consumed file (apply_changeset has written its claims to the tree) is refused, naming its id and first changeset. Give findingPaths, or findings or inputPath, not both."
                          },
                          "notes": {
                            "type": "array",
                            "description": "The person's biography as note entries, in the order they are written: each the author's own text citing the findings that support it, or the withdrawal of a held note. A finding no longer holds notes. Give notes or notesPath, not both.",
                            "items": {}
                          },
                          "notesPath": {
                            "type": "string",
                            "minLength": 1,
                            "pattern": "\\S",
                            "description": "Path to a JSON file holding {\"notes\": [...]}, the same array as notes. A note may cite a finding staged as <id>.json beside this file, which is cited and not drafted. Give notes or notesPath, not both."
            },
            "media": {
              "type": "array",
              "description": "Media objects to create or update, link to people and families, and mark or unmark as a portrait, each drafted as a createOrUpdateMedia op in an item of its own. Give media or mediaPath, not both.",
              "items": {}
            },
            "mediaPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "Path to a JSON file holding {\"media\": [...]}, the same array as media. Give media or mediaPath, not both."
            },
            "outPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "Where to write the changeset, one file for every finding given. Refused when it is this server's GEDCOM file, when the file already exists, unless overwrite is true, or when the draft has errors. Give outPath or outFolder, not both."
            },
            "reportPath": {
              "type": "string",
              "minLength": 1,
              "pattern": "\\S",
              "description": "Write the full result JSON to this file and return only a digest inline (pass verbose: true for both), so a script can read the exact result without it also filling the caller's context. The folder must exist. Refused, before any work is done, when it is this server's GEDCOM file, when the file already exists unless overwrite is true, or when it is outPath."
            },
            "overwrite": {
              "type": "boolean",
              "description": "Replace an existing file at outPath or reportPath, or in outFolder. Default false."
            },
            "verbose": {
              "type": "boolean",
              "description": "With reportPath, return the full result inline as well as writing the file, instead of the digest. With outFolder, list every decision of each changeset, not only the open ones. Default false."
            }
          }
        }
        """, schema =>
        {
            schema["properties"]!["findings"]!["items"] = JsonNode.Parse(FindingSchemas.FindingJson);
            schema["properties"]!["notes"]!["items"] = JsonNode.Parse(FindingSchemas.NoteEntryJson);
            schema["properties"]!["media"]!["items"] = JsonNode.Parse(FindingSchemas.MediaEntryJson);
            DraftChangesetSchemas.AddInputs(schema);
        });

    public static readonly string OutputSchemaJson = SchemaComposer.Compose("""
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "additionalProperties": false,
          "description": "The full result, or -- when reportPath was given without verbose -- a digest, with the full result in the report file.",
          "properties": {
            "success": { "type": "boolean", "description": "false when errors is non-empty; the changeset is then not written. Also false when a changeset of changesets has errors or, with check, its check finds one; a changeset that was written stays written, to be drafted again from corrected findings." },
            "changeset": { "type": ["object", "null"], "description": "The drafted changeset; null when the findings could not be compiled, and with outFolder, whose changesets are in their files. Absent from the digest; the report file holds it." },
            "decisions": {
              "type": "array",
              "description": "Absent from the digest; the report file holds it. With outFolder: the decisions that belong to no one changeset, always given in full: each finding set aside as not ready, a biography owed to a person who has no changeset yet, and a card no changeset was priced against.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "kind": { "type": "string", "enum": ["reused-source", "minted-source", "minted-person", "merged-citation", "kept-citation", "dropped-seed", "resolved", "open", "also-prints", "dead-end"] },
                  "detail": { "type": "string" },
                  "findings": { "type": "array", "items": { "type": "string" } }
                },
                "required": ["kind", "detail", "findings"]
              }
            },
            "items": {
              "type": "array",
              "description": "Digest only: one entry per drafted item -- its number, its target, and how many ops it carries.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "item": { "type": "integer" },
                  "target": { "type": "string" },
                  "ops": { "type": "integer" }
                },
                "required": ["item", "target", "ops"]
              }
            },
            "decisionsSummary": { "type": "string", "description": "Digest only: the decisions counted by kind; the report file holds each one." },
            "errors": { "type": "array", "items": { "type": "string" } },
            "writtenTo": { "type": ["string", "null"], "description": "The full path outPath wrote, or null; with outFolder each changeset names its own path." },
            "reportWrittenTo": { "type": ["string", "null"], "description": "The full path the result was also written to when reportPath was given, else null." }
          },
          "required": ["success", "errors", "writtenTo", "reportWrittenTo"]
        }
        """, DraftChangesetSchemas.AddOutputs);

    readonly DocumentSession _session;
    readonly ToolPaths _paths;
    readonly ToolGate _gate;
    readonly ChangesetPolicy? _policy;

    public DraftChangesetTool(DocumentSession session, ToolGate gate, ChangesetPolicy? policy = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _paths = new ToolPaths(session.DocumentPath);
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _policy = policy;
    }

    public static readonly ToolDefinition Definition = new(ToolName, Title, Description, InputSchemaJson, OutputSchemaJson, ToolBehavior.CreatesFiles);

    public McpServerTool ToMcpServerTool() =>
        Definition.CreateTool(InvokeAsync);

    // Arguments arrive as raw JsonElements so a wrong shape is reported by
    // field name rather than failing inside the SDK binder.
    Task<CallToolResult> InvokeAsync(
        JsonElement? findings = null, JsonElement? inputPath = null, JsonElement? findingPaths = null,
        JsonElement? outPath = null, JsonElement? overwrite = null, JsonElement? reportPath = null,
        JsonElement? verbose = null, JsonElement? notes = null, JsonElement? notesPath = null,
        JsonElement? media = null, JsonElement? mediaPath = null, JsonElement? outFolder = null, JsonElement? outPrefix = null,
        JsonElement? check = null, JsonElement? cards = null, JsonElement? cardsPath = null, JsonElement? studySurnames = null,
        CancellationToken cancellationToken = default)
        => HandleAsync(
            new DraftChangesetArguments(
                findings ?? default, inputPath ?? default, findingPaths ?? default, outPath ?? default, overwrite ?? default,
                reportPath ?? default, verbose ?? default, notes ?? default, notesPath ?? default, media ?? default, mediaPath ?? default)
            {
                OutFolder = outFolder ?? default, OutPrefix = outPrefix ?? default, Check = check ?? default,
                Cards = cards ?? default, CardsPath = cardsPath ?? default, StudySurnames = studySurnames ?? default,
            },
            cancellationToken);

    public Task<CallToolResult> HandleAsync(JsonElement findings, JsonElement outPath, JsonElement overwrite, CancellationToken cancellationToken) =>
        HandleAsync(new DraftChangesetArguments(findings, default, default, outPath, overwrite), cancellationToken);

    public Task<CallToolResult> HandleAsync(
        JsonElement findings, JsonElement inputPath, JsonElement outPath, JsonElement overwrite, CancellationToken cancellationToken) =>
        HandleAsync(new DraftChangesetArguments(findings, inputPath, default, outPath, overwrite), cancellationToken);

    public Task<CallToolResult> HandleAsync(DraftChangesetArguments arguments, CancellationToken cancellationToken) =>
        GatedToolRunner.RunAsync(_gate, ct => ExecuteAsync(arguments, ct), cancellationToken);

    async Task<CallToolResult> ExecuteAsync(DraftChangesetArguments arguments, CancellationToken cancellationToken)
    {
        if (!ToolArguments.TryReadOptionalString(arguments.OutPath, "outPath", out string? path, out string? error))
            return CallToolResults.Error(error!);
        if (!ToolArguments.TryReadOptionalBool(arguments.Overwrite, "overwrite", out bool replace, out error))
            return CallToolResults.Error(error!);
        string? outPath = null;
        if (path is not null && !_paths.TryWrite(path, "outPath", out outPath, out error))
            return CallToolResults.Error(error!);
        if (!ReportFile.TryRead(arguments.ReportPath, arguments.Overwrite, arguments.Verbose, _paths, out var report, out error))
            return CallToolResults.Error(error!);
        if (report is not null && outPath is not null && outPath == report.FullPath)
            return CallToolResults.Error("reportPath must differ from outPath.");
        if (!DraftFolder.TryRead(arguments, replace, _paths, out var folder, out error))
            return CallToolResults.Error(error!);
        if (!DraftCheckRequest.TryRead(arguments, _paths, out var check, out error))
            return CallToolResults.Error(error!);
        if (!ToolArguments.TryReadOptionalBool(arguments.Verbose, "verbose", out bool verbose, out error))
            return CallToolResults.Error(error!);

        if (folder is not null)
        {
            var (perPerson, refused) = await new PersonChangesetDrafter(_session, _policy, _paths).DraftAsync(arguments, folder, check, cancellationToken).ConfigureAwait(false);
            return perPerson is null ? CallToolResults.Error(refused!) : RespondPerPerson(perPerson, report, verbose);
        }

        var input = DraftInputReader.ReadFindings(arguments, _paths, out error);
        if (error is not null) return CallToolResults.Error(error);
        var notes = DraftInputReader.ReadNotes(arguments, _paths, input.Findings.Concat(input.Cited).Select(f => f.Id), out error);
        if (error is not null) return CallToolResults.Error(error);
        if (!ArgumentFile.TryResolve(arguments.Media, "media", arguments.MediaPath, "mediaPath", _paths, out var mediaElement, out error))
            return CallToolResults.Error(error!);
        var media = DraftFindingReader.ReadMedia(mediaElement);
        var inputErrors = input.Errors.Concat(notes.Errors).Concat(media.Errors).ToList();
        if (inputErrors.Count > 0)
            return Respond(new DraftChangesetResult(false, null, [], inputErrors, null), report);

        var snapshot = await _session.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        var draft = new ChangesetDrafter(new ModelDraftLookup(snapshot.Model), _policy)
            .Draft(input.Findings, [.. input.Cited, .. notes.Cited], notes.Notes, media.Media);
        if (input.Files.Count > 0) draft = draft with { Errors = FindingFileLoader.NameFiles(draft.Errors, input.Files) };

        byte[]? bytes = draft.Success ? ChangesetFileWriter.Serialize(draft.Changeset!) : null;
        string? writtenTo = null;
        if (outPath is not null && bytes is not null)
        {
            writtenTo = ChangesetFileWriter.TryWrite(outPath, bytes, replace, out string? writeError);
            if (writeError is not null) return Respond(new DraftChangesetResult(false, draft.Changeset, draft.Decisions, [writeError], null), report);
        }

        var result = new DraftChangesetResult(draft.Success, draft.Changeset, draft.Decisions, draft.Errors, writtenTo);
        if (bytes is null || (writtenTo is null && check is null)) return Respond(result, report);

        var digest = check is null ? null : new ChangesetCheck(_session.DocumentPath, _policy)
            .Run(Encoding.UTF8.GetString(bytes), check, Evidence(input, notes), cancellationToken);
        var targets = input.Findings.Select(f => f.Target.Xref).Distinct(StringComparer.Ordinal).ToList();
        var group = new PersonGroup(targets.Count == 1 ? targets[0] : "", input.Findings, notes.Notes);
        var described = DraftedChangesets.Describe(1, group, draft, bytes, writtenTo, input.Origins, digest).Quiet() with
        {
            // A changeset drafted to one file may serve several people; it names its person only when it has one.
            Target = targets.Count == 1 ? targets[0] : null,
        };
        return Respond(result with { Success = described.Success, Changesets = [described] }, report);
    }

    // The findings drafted and cited, each with its record when its file holds one.
    List<EvidenceFinding> Evidence(FindingInput input, NoteInput notes)
    {
        var records = FindingBatch.Of(input.Read, _paths).Records;
        return [.. input.Findings.Concat(input.Cited).Concat(notes.Cited).DistinctBy(f => f.Id)
            .Select(f => new EvidenceFinding(f.Id, f.Extract, records.TryGetValue(f.Id, out var record) ? FindingRecord.Read(record) : null))];
    }

    // The result is also written to the report file when one was asked for. The report never changes the outcome: a write
    // that fails leaves reportWrittenTo null and says so in an open decision. A written report quiets the response to a
    // digest of the result, unless verbose asks for both.
    static CallToolResult Respond(DraftChangesetResult result, ReportRequest? report)
    {
        if (report is null) return CallToolResults.Success(result, CallToolResults.JsonOptions);

        var reported = result with { ReportWrittenTo = report.FullPath };
        if (!ReportFile.TryWrite(reported, report, out string? error))
            return CallToolResults.Success(result with { Decisions = [.. result.Decisions, NotReported(error)] }, CallToolResults.JsonOptions);
        return CallToolResults.Success(
            report.Verbose ? reported : DraftChangesetDigest.Of(reported), CallToolResults.JsonOptions);
    }

    // One changeset per person: the report file holds every decision of each; the response lists only the open ones,
    // unless verbose asks for all.
    static CallToolResult RespondPerPerson(DraftChangesetResult result, ReportRequest? report, bool verbose)
    {
        if (report is not null)
        {
            var reported = result with { ReportWrittenTo = report.FullPath };
            if (ReportFile.TryWrite(reported, report, out string? error)) result = reported;
            else result = result with { Decisions = [.. result.Decisions, NotReported(error)] };
        }
        return CallToolResults.Success(
            verbose ? result : result with { Changesets = [.. result.Changesets!.Select(c => c.Quiet())] }, CallToolResults.JsonOptions);
    }

    static DraftDecision NotReported(string? error) => new(DraftDecisionKinds.Open, $"report not written: {error}", []);
}

public sealed record DraftChangesetArguments(
    JsonElement Findings, JsonElement InputPath, JsonElement FindingPaths, JsonElement OutPath, JsonElement Overwrite,
    JsonElement ReportPath = default, JsonElement Verbose = default, JsonElement Notes = default, JsonElement NotesPath = default,
    JsonElement Media = default, JsonElement MediaPath = default)
{
    public JsonElement OutFolder { get; init; }
    public JsonElement OutPrefix { get; init; }
    public JsonElement Check { get; init; }
    public JsonElement Cards { get; init; }
    public JsonElement CardsPath { get; init; }
    public JsonElement StudySurnames { get; init; }
}

public sealed record DraftChangesetResult(
    bool Success, JsonObject? Changeset, IReadOnlyList<DraftDecision> Decisions, IReadOnlyList<string> Errors, string? WrittenTo)
{
    /// <summary>The path the result was also written to when reportPath was given.</summary>
    public string? ReportWrittenTo { get; init; }

    /// <summary>Each changeset written or checked: one per person with outFolder, else the one drafted; absent when there is none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<DraftedChangeset>? Changesets { get; init; }

    /// <summary>With outFolder: what to write each owed biography from.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<BiographyBrief>? Briefs { get; init; }
}
