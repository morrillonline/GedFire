namespace GedFire;

/// <summary>
/// The one spelling of a local path: full, in the case and long names the file system stores, with every symbolic
/// link and junction followed. Two spellings of one file, such as an 8.3 short name or a link, canonicalize alike.
/// </summary>
public static class CanonicalPath
{
    const int MaxLinkHops = 40;

    static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    static readonly StringComparison Comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>Compares canonical paths as the platform's file system does.</summary>
    public static StringComparer Comparer { get; } = StringComparer.FromComparison(Comparison);

    /// <summary>The canonical form of <paramref name="path"/>; the part that does not exist yet is kept as given.</summary>
    public static string Of(string path) => Of(WithoutDevicePrefix(Path.GetFullPath(path)), 0);

    // \\?\C:\x and \\.\C:\x name the same file as C:\x.
    static string WithoutDevicePrefix(string fullPath) =>
        OperatingSystem.IsWindows() && fullPath.Length > 6 && (fullPath.StartsWith(@"\\?\", StringComparison.Ordinal) || fullPath.StartsWith(@"\\.\", StringComparison.Ordinal))
            && char.IsAsciiLetter(fullPath[4]) && fullPath[5] == ':'
            ? fullPath[4..]
            : fullPath;

    /// <summary>True when <paramref name="path"/> is <paramref name="folder"/> or inside it; both must be canonical.</summary>
    public static bool IsWithin(string path, string folder) =>
        string.Equals(path, folder, Comparison) ||
        path.StartsWith(Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar, Comparison);

    static string Of(string fullPath, int hops)
    {
        string root = Path.GetPathRoot(fullPath)!;
        string[] parts = fullPath[root.Length..].Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        string current = root;
        for (int i = 0; i < parts.Length; i++)
        {
            string? actual = ExistingEntry(current, parts[i]);
            if (actual is null) return Path.Combine([current, .. parts[i..]]);

            FileSystemInfo entry = Directory.Exists(actual) ? new DirectoryInfo(actual) : new FileInfo(actual);
            if (entry.LinkTarget is not null)
            {
                if (hops >= MaxLinkHops) throw new IOException($"{fullPath} has too many links to follow.");
                string target = entry.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? actual;
                return Of(Path.GetFullPath(Path.Combine([target, .. parts[(i + 1)..]])), hops + 1);
            }
            current = actual;
        }
        return current;
    }

    // Matching a name against its folder's listing returns the stored long name, whatever case or 8.3 name was given.
    static string? ExistingEntry(string folder, string name)
    {
        if (name.AsSpan().IndexOfAny('*', '?') >= 0) return null;
        try
        {
            return Directory.EnumerateFileSystemEntries(folder, name).FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
