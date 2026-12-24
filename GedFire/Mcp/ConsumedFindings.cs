using System.Text.Json;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// apply_changeset's findingPaths: the finding files of one changeset, checked
// against its findings table before anything is applied, and marked consumed
// only after the apply has written the GEDCOM. Every file is marked, or none.
// ---------------------------------------------------------------------------

/// <summary>The finding files of one changeset, as apply_changeset marks them.</summary>
public sealed class ConsumedFindings
{
    public const string SchemaJson = """
        {
          "type": "array",
          "items": { "type": "string", "minLength": 1, "pattern": "\\S" },
          "description": "The finding files of the changeset, one for each id in its findings table and no other, checked before anything is applied. After a successful apply, each drafted finding (its table entry has an item) gains {on, changeset, report} in its consumed array; one only cited stays open. A failed apply marks none."
        }
        """;

    readonly string _changeset;
    readonly string? _report;

    ConsumedFindings(IReadOnlyList<string> drafted, string changeset, string? report)
    {
        Paths = drafted;
        _changeset = changeset;
        _report = report;
    }

    /// <summary>The full path of each drafted finding's file, in the order given: the files an apply marks.</summary>
    public IReadOnlyList<string> Paths { get; }

    /// <summary>
    /// Reads <paramref name="findingPaths"/>, labelled <paramref name="at"/>; null with no error when none was given. Refused when
    /// a file is not a .json file <paramref name="paths"/> lets a tool rewrite, is not a valid finding file, when its id is not in
    /// the changeset's findings table, or when an id of the table has no file.
    /// </summary>
    public static bool TryRead(
        JsonElement findingPaths, string at, ToolPaths paths, string changesetPath, string changesetJson, string? reportPath,
        out ConsumedFindings? read, out string? error)
    {
        read = null;
        if (findingPaths.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            error = null;
            return true;
        }
        if (!ToolArguments.TryReadOptionalStringList(findingPaths, at, out var names, out error)) return false;
        if (!paths.TryWriteAll(names, at, out var fullPaths, out error)) return false;

        var faults = new List<string>();
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (path, index) in fullPaths.Select((p, i) => (p, i)))
        {
            var file = FindingFileReader.ReadPath(path);
            if (!file.IsValid || file.Id is null)
                faults.Add($"{at}[{index}] {path} is not a valid finding file: {string.Join(" ", file.Errors.DefaultIfEmpty("it has no draft.id."))}");
            else if (!ids.TryAdd(file.Id, path))
                faults.Add($"{at}[{index}] {path} names finding {file.Id} a second time.");
        }

        var table = Table(changesetJson);
        faults.AddRange(ids.Keys.Where(id => !table.ContainsKey(id))
            .Select(id => $"{at}: {ids[id]} is finding {id}, which is not in the findings of {changesetPath}."));
        faults.AddRange(table.Keys.Where(id => !ids.ContainsKey(id))
            .Select(id => $"{at}: finding {id} of {changesetPath} has no file in {at}."));
        if (faults.Count > 0)
        {
            error = $"Nothing was applied: {string.Join(" ", faults)}";
            return false;
        }

        var drafted = ids.Where(f => table[f.Key]).Select(f => f.Value).ToHashSet();
        read = new ConsumedFindings([.. fullPaths.Where(drafted.Contains)], changesetPath, reportPath);
        return true;
    }

    /// <summary>The entry each file gains for an apply on <paramref name="on"/>.</summary>
    public IEnumerable<(string Path, ConsumedMark Mark)> Marks(DateOnly on) =>
        Paths.Select(path => (path, new ConsumedMark(on.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), _changeset, _report)));

    /// <summary><paramref name="applied"/> with these files marked, when it succeeded; a failed apply marks none.</summary>
    public ChangesetResult MarkAfter(ChangesetResult applied, DateOnly on)
    {
        if (!applied.Success) return applied;
        return MarkAll([.. Marks(on)]) is { } error
            ? applied with { Log = [.. applied.Log, error], FindingsMarked = [] }
            : applied with { FindingsMarked = Paths };
    }

    /// <summary>
    /// Appends every mark, in order, so a file named twice gains two entries; every file is replaced or none. Null on success,
    /// else why nothing was marked.
    /// </summary>
    public static string? MarkAll(IReadOnlyList<(string Path, ConsumedMark Mark)> marks)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var (path, mark) in marks)
        {
            try
            {
                if (!files.TryGetValue(path, out byte[]? bytes))
                {
                    bytes = File.ReadAllBytes(path);
                    order.Add(path);
                }
                files[path] = mark.AppendTo(bytes, out string? fault) ?? throw new InvalidDataException($"{path} {fault}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                return $"no finding file was marked consumed: {ex.Message}";
            }
        }
        return FindingFileWriter.ReplaceAll([.. order.Select(path => (path, files[path]))]) is { } error
            ? $"no finding file was marked consumed: {error}"
            : null;
    }

    // Each id of the changeset's findings table, and whether it was drafted: a finding only cited has no item.
    static Dictionary<string, bool> Table(string changesetJson)
    {
        var ids = new Dictionary<string, bool>(StringComparer.Ordinal);
        try
        {
            using var document = JsonDocument.Parse(changesetJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("findings", out var table) && table.ValueKind == JsonValueKind.Array)
                foreach (var entry in table.EnumerateArray())
                    if (entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
                        ids[id.GetString()!] = entry.TryGetProperty("item", out _);
        }
        catch (JsonException)
        {
            // A changeset that is not JSON has no table; the contract refuses it before anything is applied.
        }
        return ids;
    }
}
