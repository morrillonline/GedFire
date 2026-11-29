using GedFire.Gen;

namespace GedCore.Tests;

/// <summary>A media source directory and an output directory for one test, both removed when it ends.</summary>
internal sealed class TempMediaDirs : IDisposable
{
    public string MediaDir { get; } = Path.Combine(Path.GetTempPath(), "gedfire-media-src-" + Path.GetRandomFileName());

    public string OutDir { get; } = Path.Combine(Path.GetTempPath(), "gedfire-media-out-" + Path.GetRandomFileName());

    public TempMediaDirs()
    {
        Directory.CreateDirectory(MediaDir);
        Directory.CreateDirectory(OutDir);
    }

    public MediaOptions Options => new(MediaDir, "media/");

    public void WriteMediaFile(string relativePath, string content)
    {
        string full = Path.Combine(MediaDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    /// <summary>The one family page written to the output directory.</summary>
    public string FamilyHtml() =>
        File.ReadAllText(Directory.GetFiles(OutDir, "*.html")
            .Single(f => !Path.GetFileName(f).StartsWith("index", StringComparison.OrdinalIgnoreCase)));

    public void Dispose()
    {
        Directory.Delete(MediaDir, recursive: true);
        Directory.Delete(OutDir, recursive: true);
    }
}
