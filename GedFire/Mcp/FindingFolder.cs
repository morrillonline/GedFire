using GedCore.Drafting;

namespace GedFire.Mcp;

/// <summary>The drafts of the finding files under a folder, and the files that hold none, each with why.</summary>
public sealed record FindingFolder(IReadOnlyList<DraftFinding> Findings, IReadOnlyList<string> Unread);

// ---------------------------------------------------------------------------
// Reads every finding file under a folder, its subfolders included, for what
// the quotation cleanup compares: each draft's source, locator and extract. A
// file with no readable draft is listed rather than refused, so one bad file
// leaves only its own citations in the tree.
// ---------------------------------------------------------------------------

public static class FindingFolderReader
{
    /// <summary>Reads the finding files under <paramref name="folder"/>; a file that is a link out of <paramref name="paths"/> is listed as unread.</summary>
    public static FindingFolder Read(string folder, ToolPaths paths)
    {
        var findings = new List<DraftFinding>();
        var unread = new List<string>();
        foreach (string path in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (!paths.TryRead(path, "findingsDir", out string fullPath, out string? outside))
            {
                unread.Add(outside!);
                continue;
            }
            var file = FindingFileReader.ReadPath(fullPath);
            if (file.Draft is { } draft) findings.Add(draft);
            else unread.Add(file.Errors.FirstOrDefault() ?? $"{path} has no draft.");
        }
        return new FindingFolder(findings, unread);
    }
}
