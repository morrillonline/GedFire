using GedCore.Drafting;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The findings staged near a finding file: a cite of a finding not given
// with it is read from <id>.json in the citing file's folder, or a folder
// beside that one, so it can be cited without being drafted.
// ---------------------------------------------------------------------------

public static class StagedFindings
{
    /// <summary>
    /// The drafts of the files in or next to the folders of the given finding files, named <c>&lt;id&gt;.json</c>, that their facts and relations cite and
    /// that are not themselves among the given findings. A file with no draft entry is not a finding that can be cited, and
    /// a file that is a link out of <paramref name="paths"/> is not read.
    /// </summary>
    public static IReadOnlyList<DraftFinding> CitedBeside(IEnumerable<(string File, DraftFinding Draft)> findings, ToolPaths paths) =>
        [.. FilesCitedBeside(findings, paths).Select(f => f.Draft!)];

    /// <summary>The files <see cref="CitedBeside"/> reads, each with its draft.</summary>
    public static IReadOnlyList<FindingFile> FilesCitedBeside(IEnumerable<(string File, DraftFinding Draft)> findings, ToolPaths paths)
    {
        var given = findings.ToList();
        return Read(given.Select(g => (g.File, g.Draft.CitedIds)), given.Select(g => g.Draft.Id), paths);
    }

    /// <summary>The drafts of the files beside <paramref name="file"/> that <paramref name="ids"/> name, other than the <paramref name="known"/> findings.</summary>
    public static IReadOnlyList<DraftFinding> NamedBeside(string file, IEnumerable<string> ids, IEnumerable<string> known, ToolPaths paths) =>
        [.. Read([(file, ids)], known, paths).Select(f => f.Draft!)];

    static List<FindingFile> Read(IEnumerable<(string File, IEnumerable<string> Ids)> citers, IEnumerable<string> known, ToolPaths paths)
    {
        var seen = known.ToHashSet(StringComparer.Ordinal);
        var found = new List<FindingFile>();
        foreach (var (file, ids) in citers)
        {
            if (Path.GetDirectoryName(file) is not { } folder) continue;
            foreach (string id in ids.Where(id => !seen.Contains(id) && IsFileName(id)))
                if (Folders(folder, paths).Select(f => Staged(f, id, paths)).FirstOrDefault(f => f is not null) is { } staged && seen.Add(id))
                    found.Add(staged);
        }
        return found;
    }

    // The citing folder first, then the folders beside it, such as another person's.
    static IEnumerable<string> Folders(string folder, ToolPaths paths)
    {
        yield return folder;
        if (Path.GetDirectoryName(folder) is not { } parent || !paths.TryRead(parent, "findings folder", out string fullParent, out _)) yield break;
        foreach (string sibling in Directory.EnumerateDirectories(fullParent).Order(StringComparer.OrdinalIgnoreCase))
            yield return sibling;
    }

    static FindingFile? Staged(string folder, string id, ToolPaths paths)
    {
        string path = Path.Combine(folder, id + ".json");
        if (!File.Exists(path) || !paths.TryRead(path, "staged finding", out string fullPath, out _)) return null;
        var staged = FindingFileReader.ReadPath(fullPath);
        return staged.Draft is { } cited && cited.Id == id ? staged : null;
    }

    // A cited id names a file only when it cannot reach outside the folder.
    static bool IsFileName(string id) => id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !id.StartsWith('.');
}
