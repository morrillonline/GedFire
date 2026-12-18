using System.Text.Json;
using System.Text.RegularExpressions;
using GedCore.Drafting;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// Loads finding files for draft_changeset's findingPaths. A file that is not
// ready (no draft, or draftGaps) is reported by name so the stage that owns
// the gap can fix it, rather than compiling a draft with a hole in it.
// ---------------------------------------------------------------------------

/// <summary>One finding file as loaded for drafting: its draft when ready, otherwise why not.</summary>
public sealed record LoadedFindingFile(string Name, DraftFinding? Finding, IReadOnlyList<string> Errors);

/// <summary>
/// The drafts of a set of finding files; <see cref="Files"/> holds each finding's file, in order. <see cref="Cited"/> holds the
/// findings staged beside them that they cite but that are not among them: those are cited, never drafted.
/// </summary>
public sealed record LoadedFindings(IReadOnlyList<DraftFinding> Findings, IReadOnlyList<string> Files, IReadOnlyList<string> Errors)
{
    public IReadOnlyList<DraftFinding> Cited { get; init; } = [];
}

public static partial class FindingFileLoader
{
    /// <summary>
    /// The drafts of finding files already read; the findings are empty when any file has an error, each naming its file. A
    /// finding ruled unmatched is about nobody in the tree, so it is left out, and a consumed finding is closed, so it is refused.
    /// The findings they cite are read from beside them, inside <paramref name="paths"/>.
    /// </summary>
    public static LoadedFindings Load(IReadOnlyList<FindingFile> files, ToolPaths paths)
    {
        var loaded = files.Where(f => !(f.IsValid && f.IsUnmatched)).Select(ForDrafting).ToList();
        if (loaded.Count == 0)
            return new LoadedFindings([], [], ["every finding file is ruled unmatched, so there is nothing to draft."]);
        var errors = files.Select(f => f.ConsumedReason).OfType<string>().ToList();
        errors.AddRange(loaded.SelectMany(f => f.Errors));
        if (errors.Count > 0) return new LoadedFindings([], [], errors);

        var cited = StagedFindings.CitedBeside(loaded.Select(f => (f.Name, f.Finding!)), paths);
        return new LoadedFindings([.. loaded.Select(f => f.Finding!)], [.. loaded.Select(f => f.Name)], [])
        {
            Cited = cited,
        };
    }

    /// <summary>Reads one finding file's stream; <paramref name="name"/> labels its errors.</summary>
    public static LoadedFindingFile Read(Stream stream, string name) => ForDrafting(FindingFileReader.Read(stream, name));

    /// <summary>Reads the draft entry of one finding file's stream; <paramref name="name"/> labels its errors.</summary>
    public static bool TryRead(Stream stream, string name, out DraftFinding? finding, out List<string> errors)
    {
        var loaded = Read(stream, name);
        finding = loaded.Finding;
        errors = [.. loaded.Errors];
        return finding is not null;
    }

    /// <summary>The file as draft_changeset takes it: anything that keeps it from drafting is an error.</summary>
    public static LoadedFindingFile ForDrafting(FindingFile file)
    {
        IReadOnlyList<string> errors = file.NotReadyReason is { } reason ? [reason, .. file.Errors] : file.Errors;
        return new LoadedFindingFile(file.Name, errors.Count == 0 ? file.Draft : null, errors);
    }

    /// <summary>Rewrites the <c>findings[i]</c> a draft check names to the file the i-th finding came from.</summary>
    public static IReadOnlyList<string> NameFiles(IReadOnlyList<string> errors, IReadOnlyList<string> files) =>
        [.. errors.Select(e => FindingIndex().Replace(e, m =>
            int.Parse(m.Groups[1].Value) is var i && i < files.Count ? $"{files[i]} (findings[{i}])" : m.Value))];

    [GeneratedRegex(@"findings\[(\d+)\]")]
    private static partial Regex FindingIndex();
}
