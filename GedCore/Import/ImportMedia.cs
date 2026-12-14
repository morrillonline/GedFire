using GedCore.Apply;
using GedCore.Gedzip;

namespace GedCore.Import;

/// <summary>Where an imported tree's media files are read from, addressed by the <c>FILE</c> payload that names each.</summary>
public interface IImportMedia
{
    /// <summary>A stream over the named file's bytes, or null when the source does not hold it. The caller disposes it.</summary>
    Stream? Open(string filePayload);
}

/// <summary>Media inside a GEDZIP archive, named by archive path.</summary>
public sealed class GedzipImportMedia(GedzipPackage package) : IImportMedia
{
    public Stream? Open(string filePayload)
    {
        string path = MediaPaths.UnescapeFilePath(filePayload);
        return package.MediaPaths.Contains(path, StringComparer.Ordinal) ? package.OpenMedia(path) : null;
    }
}

/// <summary>Media beside a plain GEDCOM file: a relative path resolves against its folder; an absolute path or file URI stands as given.</summary>
public sealed class FolderImportMedia(string folder) : IImportMedia
{
    public Stream? Open(string filePayload)
    {
        string? path = LocalPath(filePayload);
        return path is not null && File.Exists(path) ? File.OpenRead(path) : null;
    }

    string? LocalPath(string payload)
    {
        if (MediaPaths.IsAbsoluteUrl(payload)) return null;
        if (payload.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            return Uri.TryCreate(payload, UriKind.Absolute, out var uri) ? uri.LocalPath : null;
        string path = MediaPaths.UnescapeFilePath(payload);
        return Path.IsPathRooted(path) ? path : Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
    }
}

/// <summary>A source with no media files, for a tree read from a stream alone.</summary>
public sealed class NoImportMedia : IImportMedia
{
    public Stream? Open(string filePayload) => null;
}
