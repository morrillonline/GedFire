using GedFire.Gen;
using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>MediaStager, reached through <c>SiteGenerator.Generate</c>: referenced media files are copied into the site's media folder.</summary>
public class MediaStagerTests : IDisposable
{
    readonly TempMediaDirs _dirs = new();

    public void Dispose() => _dirs.Dispose();

    [Fact]
    public void Staging_CopiesReferencedFile_LeavesUnreferencedFileAlone()
    {
        _dirs.WriteMediaFile("husband.jpg", "jpeg-bytes");
        _dirs.WriteMediaFile("will.pdf", "pdf-bytes");
        _dirs.WriteMediaFile("unreferenced.jpg", "not-referenced-by-any-op");

        new SiteGenerator(Build55(SiteFixtures.MediaGed), Template, _dirs.Options).Generate(_dirs.OutDir);

        Assert.Equal("jpeg-bytes", File.ReadAllText(Path.Combine(_dirs.OutDir, "media", "husband.jpg")));
        Assert.Equal("pdf-bytes", File.ReadAllText(Path.Combine(_dirs.OutDir, "media", "will.pdf")));
        Assert.False(File.Exists(Path.Combine(_dirs.OutDir, "media", "unreferenced.jpg")));
    }

    [Fact]
    public void Staging_KeepsTheFilesRelativePath()
    {
        _dirs.WriteMediaFile("photos/husband.jpg", "jpeg-bytes");
        string ged = SiteFixtures.MediaGed.Replace("1 FILE husband.jpg", "1 FILE photos/husband.jpg");

        new SiteGenerator(Build55(ged), Template, _dirs.Options).Generate(_dirs.OutDir);

        Assert.Equal("jpeg-bytes", File.ReadAllText(Path.Combine(_dirs.OutDir, "media", "photos", "husband.jpg")));
    }
}
