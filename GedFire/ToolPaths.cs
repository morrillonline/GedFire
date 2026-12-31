namespace GedFire;

/// <summary>
/// Where the tools may read and write: only inside the GEDCOM's folder, and never over the GEDCOM itself. A path an
/// agent passes is untrusted, so network, device and alternate-stream paths are refused, and every path is judged
/// by its canonical form, so no link or alternate spelling reaches outside the folder or onto the GEDCOM.
/// </summary>
public sealed class ToolPaths
{
    public const string OutputExtension = ".json";

    readonly string? _gedcom;

    public ToolPaths(string gedcomPath)
    {
        if (string.IsNullOrWhiteSpace(gedcomPath)) throw new ArgumentException("Path must not be empty.", nameof(gedcomPath));
        _gedcom = CanonicalPath.Of(gedcomPath);
        Root = Path.GetDirectoryName(_gedcom) ?? _gedcom;
    }

    ToolPaths(string root, string? gedcom)
    {
        Root = root;
        _gedcom = gedcom;
    }

    /// <summary>Paths inside <paramref name="folder"/>, for a tool that has no GEDCOM.</summary>
    public static ToolPaths Within(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) throw new ArgumentException("Path must not be empty.", nameof(folder));
        return new ToolPaths(CanonicalPath.Of(folder), null);
    }

    /// <summary>The GEDCOM, canonical; null for a tool that has none.</summary>
    public string? GedcomPath => _gedcom;

    /// <summary>The GEDCOM's folder, canonical: every path a tool reads or writes is inside it.</summary>
    public string Root { get; }

    /// <summary>True when the canonical <paramref name="fullPath"/> is the GEDCOM.</summary>
    public bool IsGedcom(string fullPath) => _gedcom is not null && string.Equals(fullPath, _gedcom, StringComparison.OrdinalIgnoreCase);

    /// <summary>A file or folder to read, inside <see cref="Root"/>.</summary>
    public bool TryRead(string? path, string field, out string fullPath, out string? error) =>
        TryResolve(path, field, out fullPath, out error);

    /// <summary>A file to read, inside <see cref="Root"/>; a path outside it is refused with <paramref name="outsideAdvice"/>, saying what to do instead.</summary>
    public bool TryRead(string? path, string field, string outsideAdvice, out string fullPath, out string? error) =>
        TryResolve(path, field, out fullPath, out error, outsideAdvice);

    /// <summary>Each file to read, inside <see cref="Root"/>; an error names the first refused, as <paramref name="field"/>[index].</summary>
    public bool TryReadAll(IReadOnlyList<string> paths, string field, out IReadOnlyList<string> fullPaths, out string? error) =>
        TryResolveAll(paths, field, TryRead, out fullPaths, out error);

    /// <summary>Each file to rewrite in place, inside <see cref="Root"/> and named with <see cref="OutputExtension"/>.</summary>
    public bool TryWriteAll(IReadOnlyList<string> paths, string field, out IReadOnlyList<string> fullPaths, out string? error) =>
        TryResolveAll(paths, field, (string? path, string at, out string full, out string? fault) => TryWrite(path, at, out full, out fault),
            out fullPaths, out error);

    /// <summary>A folder to write into, inside <see cref="Root"/>.</summary>
    public bool TryWriteFolder(string? path, string field, out string fullPath, out string? error) =>
        TryResolve(path, field, out fullPath, out error);

    /// <summary>A file to write, inside <see cref="Root"/>, other than the GEDCOM; with <paramref name="extension"/>, named with it.</summary>
    public bool TryWrite(string? path, string field, out string fullPath, out string? error, string? extension = OutputExtension)
    {
        if (!TryResolve(path, field, out fullPath, out error)) return false;
        if (IsGedcom(fullPath))
            error = $"{field} {fullPath} is the GEDCOM file itself and would be overwritten; choose another file.";
        else if (extension is not null && !fullPath.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            error = $"{field} {fullPath} must be a {extension} file.";
        return error is null;
    }

    delegate bool Resolver(string? path, string field, out string fullPath, out string? error);

    static bool TryResolveAll(
        IReadOnlyList<string> paths, string field, Resolver resolve, out IReadOnlyList<string> fullPaths, out string? error)
    {
        var resolved = new List<string>(paths.Count);
        fullPaths = resolved;
        error = null;
        for (int i = 0; i < paths.Count; i++)
        {
            if (!resolve(paths[i], $"{field}[{i}]", out string full, out error)) return false;
            resolved.Add(full);
        }
        return true;
    }

    bool TryResolve(string? path, string field, out string fullPath, out string? error, string? outsideAdvice = null)
    {
        fullPath = "";
        error = null;
        string trimmed = path?.Trim() ?? "";
        if (trimmed.Length == 0)
            error = $"{field} must not be blank.";
        else if (RemoteOrDeviceReason(trimmed) is { } reason)
            error = $"{field} {trimmed} is {reason}; tools use only files in {Root}.";
        else
        {
            try
            {
                fullPath = CanonicalPath.Of(trimmed);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException)
            {
                error = $"{field} {trimmed} is not a usable path: {ex.Message}";
                return false;
            }
            if (!CanonicalPath.IsWithin(fullPath, Root))
                error = outsideAdvice is null
                    ? $"{field} {fullPath} is outside {Root}, the GEDCOM's folder; tools read and write only there."
                    : $"{field} {fullPath} is outside {Root}, the GEDCOM's folder. {outsideAdvice}";
        }
        return error is null;
    }

    // Opening any of these can reach another machine, a raw device or a hidden stream of a file.
    static string? RemoteOrDeviceReason(string path)
    {
        // Windows reads either slash as a separator, so a mixed pair names a machine too.
        if (path is ['\\' or '/', '\\' or '/', ..])
            return "a network or device path";
        if (path.Contains("://", StringComparison.Ordinal) || path.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            return "a URI, not a file path";
        if (path.AsSpan().IndexOfAny('*', '?') >= 0)
            return "a wildcard, not a file path";
        if (OperatingSystem.IsWindows() && path.IndexOf(':', 2) >= 0)
            return "an alternate data stream or device path";
        return null;
    }
}
