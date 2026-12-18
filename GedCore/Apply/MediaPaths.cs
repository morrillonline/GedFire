namespace GedCore.Apply;

/// <summary>
/// Conversion between the logical (filesystem-style) path a changeset author
/// writes and the percent-escaped form GEDCOM 7 requires for a relative
/// <c>FILE</c> payload (a "File Reference" is a URI reference; characters
/// outside the unreserved URI set must be percent-encoded). Escaping is
/// segment-wise so the '/' path delimiter itself is never encoded. Absolute
/// URLs (<c>http://</c>/<c>https://</c>) pass through unchanged in both
/// directions — GEDCOM 7 treats an already-valid URI as-is.
///
/// Shared by the Media changeset op (<c>MediaOps.cs</c>) and GEDZIP
/// read/write (Subproject K), which converts between archive paths (never
/// escaped) and <c>FILE</c> payloads (always escaped) at the same boundary.
/// </summary>
public static class MediaPaths
{
    public static bool IsAbsoluteUrl(string path) =>
        path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>Logical path → GEDCOM <c>FILE</c> payload.</summary>
    public static string EscapeFilePath(string path) =>
        IsAbsoluteUrl(path)
            ? path
            : string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    /// <summary>GEDCOM <c>FILE</c> payload → logical (filesystem) path.</summary>
    public static string UnescapeFilePath(string path) =>
        IsAbsoluteUrl(path)
            ? path
            : string.Join('/', path.Split('/').Select(Uri.UnescapeDataString));

    /// <summary>
    /// The file a relative <c>FILE</c> payload names inside <paramref name="folder"/>; null for a URL, a <c>file:</c> URI,
    /// a rooted, drive or network path, or one that climbs out of the folder. Nothing is opened to decide.
    /// </summary>
    public static string? ResolveWithin(string folder, string payload)
    {
        if (IsAbsoluteUrl(payload)) return null;
        string relative = UnescapeFilePath(payload);
        if (!IsContainedRelative(relative)) return null;

        string root = Path.GetFullPath(folder);
        string full = Path.GetFullPath(Path.Combine(root, relative.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar)));
        string prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    /// <summary>
    /// True when a logical path stays inside the folder it is read against: relative, naming no drive, machine or URI
    /// scheme (no colon), and never climbing above where it starts.
    /// </summary>
    public static bool IsContainedRelative(string logicalPath)
    {
        string path = logicalPath.Replace('\\', '/');
        if (path.Length == 0 || path.StartsWith('/') || path.Contains(':')) return false;
        int depth = 0;
        foreach (string segment in path.Split('/'))
        {
            if (segment == "..") { if (--depth < 0) return false; }
            else if (segment is not ("" or ".")) depth++;
        }
        return true;
    }
}
