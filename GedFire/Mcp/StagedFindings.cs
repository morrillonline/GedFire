using GedCore.Drafting;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The findings staged beside a finding file: a cite of a finding not given
// with it is read from <id>.json in the citing file's folder, whatever that
// finding's target or status, so it can be cited without being drafted.
// ---------------------------------------------------------------------------

public static class StagedFindings
{
    /// <summary>
    /// The drafts of the files beside the given finding files, named <c>&lt;id&gt;.json</c>, that their facts and relations cite and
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
            {
                string path = Path.Combine(folder, id + ".json");
                if (!File.Exists(path) || !paths.TryRead(path, "staged finding", out string fullPath, out _)) continue;
                var staged = FindingFileReader.ReadPath(fullPath);
                if (staged.Draft is { } cited && cited.Id == id && seen.Add(id)) found.Add(staged);
            }
        }
        return found;
    }

    // A cited id names a file only when it cannot reach outside the folder.
    static bool IsFileName(string id) => id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !id.StartsWith('.');
}
