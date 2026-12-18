using System.Text.Json;
using GedCore.Drafting;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// Reads what draft_changeset compiles: the findings, from one of its three
// forms, and the biography's notes. Each finding keeps where it came from,
// so the result can name its file and the hash of what determined the
// changeset in it.
// ---------------------------------------------------------------------------

/// <summary>Where a finding given to draft_changeset came from: its file when it has one, and the hash of its draft and argument.</summary>
public sealed record FindingOrigin(string? File, string? Sha256);

/// <summary>
/// The findings a draft is compiled from. <see cref="Files"/> names the file each came from when they came from findingPaths, so
/// a check can name it; <see cref="Cited"/> holds the findings staged beside those files that they cite, which are cited but
/// not drafted; <see cref="Read"/> holds every finding file read, whether or not it is drafted.
/// </summary>
sealed record FindingInput(IReadOnlyList<DraftFinding> Findings, IReadOnlyList<string> Errors, IReadOnlyList<string> Files)
{
    public static readonly FindingInput None = new([], [], []);

    public IReadOnlyList<DraftFinding> Cited { get; init; } = [];
    public IReadOnlyList<FindingFile> Read { get; init; } = [];
    public IReadOnlyDictionary<string, FindingOrigin> Origins { get; init; } = new Dictionary<string, FindingOrigin>();
}

/// <summary>Notes, and the findings they cite that are staged beside the notes file without being among the findings given.</summary>
sealed record NoteInput(IReadOnlyList<DraftNote> Notes, IReadOnlyList<string> Errors, IReadOnlyList<DraftFinding> Cited);

static class DraftInputReader
{
    /// <summary>
    /// The findings, from at most one of the findings argument, the inputPath file and the finding files. With notes or media
    /// they may be left out, for a biography that cites only findings staged beside its notes file. Every file is inside
    /// <paramref name="paths"/>.
    /// </summary>
    public static FindingInput ReadFindings(DraftChangesetArguments arguments, ToolPaths paths, out string? error)
    {
        error = null;
        if (Given(arguments.FindingPaths))
        {
            if (Given(arguments.Findings) || Given(arguments.InputPath)) error = "give findingPaths, or findings or inputPath, not both.";
            return error is null ? FromFiles(arguments.FindingPaths, paths) : FindingInput.None;
        }

        if (!TryReadEntries(arguments, paths, out var entries, out error) || LeftOut(arguments, entries)) return FindingInput.None;
        var (read, readErrors) = DraftFindingReader.Read(entries);
        return new FindingInput(read, readErrors, []) { Origins = readErrors.Count == 0 ? EntryOrigins(read, entries) : new Dictionary<string, FindingOrigin>() };
    }

    /// <summary>The findings array given inline or by inputPath.</summary>
    public static bool TryReadEntries(DraftChangesetArguments arguments, ToolPaths paths, out JsonElement entries, out string? error) =>
        ArgumentFile.TryResolve(arguments.Findings, "findings", arguments.InputPath, "inputPath", paths, out entries, out error);

    /// <summary>Whether no findings were given because notes or media are drafted alone.</summary>
    public static bool LeftOut(DraftChangesetArguments arguments, JsonElement entries) =>
        !Given(entries) && (Given(arguments.Notes) || Given(arguments.NotesPath) || Given(arguments.Media) || Given(arguments.MediaPath));

    /// <summary>Each named finding file, inside <paramref name="toolPaths"/>, read once, with where it came from.</summary>
    public static bool TryReadFiles(
        JsonElement paths, ToolPaths toolPaths, out IReadOnlyList<(FindingFile File, FindingOrigin Origin)> files, out string? error)
    {
        files = [];
        if (!ToolArguments.TryReadOptionalStringList(paths, "findingPaths", out var names, out error)) return false;
        if (names.Count == 0)
        {
            error = "findingPaths must name at least one finding file.";
            return false;
        }
        if (!toolPaths.TryReadAll(names, "findingPaths", out var fullPaths, out error)) return false;
        files = [.. fullPaths.Select(path =>
        {
            var file = FindingFileReader.ReadPath(path, out byte[]? bytes);
            return (file, new FindingOrigin(path, bytes is null ? null : FindingDraftHash.OfFile(bytes)));
        })];
        return true;
    }

    /// <param name="known">The ids of the findings already given, which are not read again from beside the notes file.</param>
    public static NoteInput ReadNotes(DraftChangesetArguments arguments, ToolPaths paths, IEnumerable<string> known, out string? error)
    {
        if (!ArgumentFile.TryResolve(arguments.Notes, "notes", arguments.NotesPath, "notesPath", paths, out var notes, out error))
            return new NoteInput([], [], []);
        var (read, errors) = DraftFindingReader.ReadNotes(notes);
        if (!ToolArguments.TryReadOptionalString(arguments.NotesPath, "notesPath", out string? path, out _) || path is null
            || !paths.TryRead(path, "notesPath", out string fullPath, out _))
            return new NoteInput(read, errors, []);

        var ids = read.SelectMany(n => n.Cites).Select(c => c.Finding!).Distinct(StringComparer.Ordinal);
        return new NoteInput(read, errors, StagedFindings.NamedBeside(fullPath, ids, known, paths));
    }

    public static bool Given(JsonElement element) => element.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);

    static FindingInput FromFiles(JsonElement paths, ToolPaths toolPaths)
    {
        if (!TryReadFiles(paths, toolPaths, out var files, out string? error)) return new FindingInput([], [error!], []);
        var loaded = FindingFileLoader.Load([.. files.Select(f => f.File)], toolPaths);
        return new FindingInput(loaded.Findings, loaded.Errors, loaded.Files)
        {
            Cited = loaded.Cited,
            Read = [.. files.Select(f => f.File)],
            Origins = files.Where(f => f.File.Id is not null).GroupBy(f => f.File.Id!).ToDictionary(g => g.Key, g => g.First().Origin),
        };
    }

    static Dictionary<string, FindingOrigin> EntryOrigins(IReadOnlyList<DraftFinding> findings, JsonElement entries)
    {
        var origins = new Dictionary<string, FindingOrigin>(StringComparer.Ordinal);
        foreach (var (finding, entry) in findings.Zip(entries.EnumerateArray()))
            origins.TryAdd(finding.Id, new FindingOrigin(null, FindingDraftHash.OfEntry(entry)));
        return origins;
    }
}
