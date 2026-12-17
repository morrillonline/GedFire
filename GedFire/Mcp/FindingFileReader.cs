using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Drafting;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// Reads one finding file against the finding-file contract (gedfire schema
// finding-file): draft, argument, verdict, draftGaps, record, consumed and the
// caller's meta. Shape faults, a top-level key outside the contract, and a draft.id that
// differs from the file name are errors; what only blocks drafting (no
// draft, draftGaps) is left to the caller to treat as an error or as "not
// ready".
// ---------------------------------------------------------------------------

/// <summary>One finding file as read against the finding-file contract.</summary>
public sealed record FindingFile(string Name)
{
    /// <summary>draft.id as written, even when the draft is otherwise invalid; null when there is none.</summary>
    public string? Id { get; init; }

    /// <summary>The draft entry with any argument beside it applied; null when absent or invalid.</summary>
    public DraftFinding? Draft { get; init; }

    public bool HasDraft { get; init; }

    /// <summary>Whether the file held a JSON object at all; readiness is judged only then.</summary>
    public bool Parsed { get; init; }

    /// <summary>The record slot, already checked as match_record input; null when absent.</summary>
    public JsonElement? Record { get; init; }

    public IReadOnlyList<string> Gaps { get; init; } = [];
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Correlation's verdict: match (the record is about draft.target), unmatched (about nobody in the tree), or null when not yet correlated.</summary>
    public string? Verdict { get; init; }

    /// <summary>A finding ruled about nobody in the tree; nothing is drafted from it.</summary>
    public bool IsUnmatched => Verdict == UnmatchedVerdict;

    /// <summary>A valid search that found nothing; it is never drafted, cited or scored.</summary>
    public bool IsDeadEnd => Draft?.IsDeadEnd == true;

    /// <summary>The finding's claims are in the tree: a correlation edit or a new draft of it is refused.</summary>
    public bool IsConsumed => Consumed.Count > 0;

    /// <summary>Each apply that wrote the finding's claims to the tree, in apply order.</summary>
    public IReadOnlyList<ConsumedMark> Consumed { get; init; } = [];

    /// <summary>Why the finding is closed to correction, naming its id and the first changeset that consumed it; null when open.</summary>
    public string? ConsumedReason =>
        IsConsumed ? $"{Id ?? Name} is consumed: changeset {Consumed[0].Changeset} wrote its claims to the tree on {Consumed[0].On}, so it is the record of what was applied and is closed to correction." : null;

    public const string MatchVerdict = "match";
    public const string UnmatchedVerdict = "unmatched";

    public bool IsValid => Errors.Count == 0;

    /// <summary>Why the file cannot be drafted although its shape is valid, or null when it can.</summary>
    public string? NotReadyReason =>
        !Parsed ? null
        : Gaps.Count > 0 ? $"{Name} has draftGaps: {string.Join("; ", Gaps)}. Supply them at the stage that owns them and re-run correlation with --force."
        : !HasDraft ? $"{Name} has no draft; correlate the finding to write one."
        : null;

    public bool ReadyToDraft => IsValid && NotReadyReason is null && !IsDeadEnd && !IsConsumed;
}

public static class FindingFileReader
{
    public static readonly IReadOnlyList<string> Keys = ["draft", "argument", "verdict", "draftGaps", "record", "consumed", "meta"];

    // A search that found nothing is about no record, so it is never correlated, argued or left with gaps.
    static readonly string[] DeadEndRefuses = ["verdict", "argument", "draftGaps", "record"];

    static readonly string[] RecordKeys = ["persons", "relationships", "event"];

    /// <summary>Reads the file at <paramref name="fullPath"/>; a file that cannot be opened comes back with that error.</summary>
    public static FindingFile ReadPath(string fullPath) => ReadPath(fullPath, out _);

    /// <summary>Reads the file once, also giving the <paramref name="bytes"/> it was read from; null when it could not be opened.</summary>
    public static FindingFile ReadPath(string fullPath, out byte[]? bytes)
    {
        bytes = null;
        try
        {
            bytes = File.ReadAllBytes(fullPath);
            return Read(new MemoryStream(bytes), fullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new FindingFile(fullPath) { Errors = [$"{fullPath} could not be read: {ex.Message}"] };
        }
    }

    /// <summary>Reads one finding file's stream; <paramref name="name"/> labels its errors and is checked against draft.id.</summary>
    public static FindingFile Read(Stream stream, string name)
    {
        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(stream);
            root = document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            return new FindingFile(name) { Errors = [$"{name} is not valid JSON: {ex.Message}"] };
        }
        if (root.ValueKind != JsonValueKind.Object)
            return new FindingFile(name) { Errors = [$"{name} must hold a finding object, not {ToolArguments.Describe(root)}."] };

        var errors = UnknownKeyErrors(root, name).ToList();
        errors.AddRange(DeadEndKeyErrors(root, name));
        var gaps = ReadGaps(root, name, errors);
        CheckMeta(root, name, errors);
        var consumed = ConsumedMark.ReadAll(root, name, errors);
        var record = ReadRecord(root, name, errors);
        var argument = ReadArgument(root, name, errors);
        string? verdict = ReadVerdict(root, name, errors);
        var (id, draft, hasDraft) = ReadDraft(root, name, argument, errors);
        if (id is not null && Path.GetFileNameWithoutExtension(name) != id)
            errors.Add($"{name}: draft.id \"{id}\" differs from the file name; name the file {id}.json.");

        return new FindingFile(name)
        {
            Parsed = true, Id = id, Draft = draft, HasDraft = hasDraft, Record = record, Gaps = gaps, Errors = errors, Verdict = verdict,
            Consumed = consumed,
        };
    }

    // A match is argued; a finding about nobody in the tree has no argument to carry.
    static string? ReadVerdict(JsonElement root, string name, List<string> errors)
    {
        if (!root.TryGetProperty("verdict", out var verdict) || verdict.ValueKind == JsonValueKind.Null) return null;
        string? value = verdict.ValueKind == JsonValueKind.String ? verdict.GetString() : null;
        bool argued = root.TryGetProperty("argument", out var argument) && argument.ValueKind != JsonValueKind.Null;
        if (value is not (FindingFile.MatchVerdict or FindingFile.UnmatchedVerdict))
            errors.Add($"{name}: verdict must be match or unmatched.");
        else if (value == FindingFile.MatchVerdict && !argued)
            errors.Add($"{name}: verdict match needs the argument that says why the record is about draft.target.");
        else if (value == FindingFile.UnmatchedVerdict && argued)
            errors.Add($"{name}: verdict unmatched takes no argument: the record is about nobody in the tree.");
        return value;
    }

    static IEnumerable<string> UnknownKeyErrors(JsonElement root, string name) =>
        root.EnumerateObject().Select(p => p.Name).Where(key => !Keys.Contains(key))
            .Select(key => $"{name}: \"{key}\" is not a finding-file key; accepted keys: {string.Join(", ", Keys)}.");

    static IEnumerable<string> DeadEndKeyErrors(JsonElement root, string name) =>
        root.TryGetProperty("draft", out var draft) && DraftFindingReader.IsDeadEnd(draft)
            ? DeadEndRefuses.Where(key => root.TryGetProperty(key, out _))
                .Select(key => $"{name}: \"{key}\" does not belong beside a dead end: a search that found nothing is never correlated or drafted.")
            : [];

    static List<string> ReadGaps(JsonElement root, string name, List<string> errors)
    {
        var gaps = new List<string>();
        if (!root.TryGetProperty("draftGaps", out var list) || list.ValueKind == JsonValueKind.Null) return gaps;
        if (list.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{name}: draftGaps must be an array of strings.");
            return gaps;
        }

        int index = 0;
        foreach (var gap in list.EnumerateArray())
        {
            if (gap.ValueKind == JsonValueKind.String) gaps.Add(gap.GetString()!);
            else errors.Add($"{name}: draftGaps[{index}] must be a string.");
            index++;
        }
        return gaps;
    }

    // meta belongs to the caller: only its slot's shape is checked, never its content.
    static void CheckMeta(JsonElement root, string name, List<string> errors)
    {
        if (root.TryGetProperty("meta", out var meta) && meta.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null))
            errors.Add($"{name}: meta must be an object.");
    }

    static JsonElement? ReadRecord(JsonElement root, string name, List<string> errors)
    {
        if (!root.TryGetProperty("record", out var record) || record.ValueKind == JsonValueKind.Null) return null;
        if (record.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{name}: record must be an object with persons, and optional relationships and event.");
            return null;
        }

        int before = errors.Count;
        foreach (var key in record.EnumerateObject().Select(p => p.Name).Where(key => !RecordKeys.Contains(key)))
            errors.Add($"{name}: record.{key} is not a recognized field; accepted fields: {string.Join(", ", RecordKeys)}.");
        if (errors.Count == before && !MatchRecordRequestReader.TryRead(
                Member(record, "persons"), Member(record, "relationships"), Member(record, "event"), default, out _, out string? error))
            errors.Add($"{name}: record.{error}");
        return errors.Count == before ? record : null;
    }

    static JsonElement Member(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value : default;

    static (string? Id, DraftFinding? Draft, bool HasDraft) ReadDraft(JsonElement root, string name, JsonObject? argument, List<string> errors)
    {
        if (!root.TryGetProperty("draft", out var draft) || draft.ValueKind == JsonValueKind.Null) return (null, null, false);
        string? id = draft.ValueKind == JsonValueKind.Object && draft.TryGetProperty("id", out var given)
                     && given.ValueKind == JsonValueKind.String ? given.GetString() : null;

        using var single = JsonDocument.Parse("[" + draft.GetRawText() + "]");
        var (read, readErrors) = DraftFindingReader.Read(single.RootElement);
        errors.AddRange(readErrors.Select(e => $"{name}: {e.Replace("findings[0]", "draft")}"));
        if (readErrors.Count > 0) return (id, null, true);
        return (id, argument is null ? read[0] : read[0] with { Argument = argument }, true);
    }

    static JsonObject? ReadArgument(JsonElement root, string name, List<string> errors)
    {
        if (!root.TryGetProperty("argument", out var argument) || argument.ValueKind == JsonValueKind.Null) return null;
        var argumentErrors = new List<string>();
        var carried = FindingArgumentReader.Read(argument, "argument", argumentErrors);
        errors.AddRange(argumentErrors.Select(e => $"{name}: {e}"));
        return carried;
    }
}
