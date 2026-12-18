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

/// <summary>
/// Media beside a plain GEDCOM file: a relative path resolves against its folder. A path that is absolute, names
/// another machine or climbs out of the folder is not opened, so an untrusted file cannot pull in other files.
/// </summary>
public sealed class FolderImportMedia(string folder) : IImportMedia
{
    public Stream? Open(string filePayload) =>
        MediaPaths.ResolveWithin(folder, filePayload) is { } path && File.Exists(path) ? File.OpenRead(path) : null;
}

/// <summary>A source with no media files, for a tree read from a stream alone.</summary>
public sealed class NoImportMedia : IImportMedia
{
    public Stream? Open(string filePayload) => null;
}
