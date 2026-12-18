using GedCore.Import;

namespace GedCore.Tests;

public sealed class ImportMediaTests : IDisposable
{
    readonly string _outside = Directory.CreateTempSubdirectory("gedfire-import-media-").FullName;
    readonly string _source;
    readonly string _secret;

    public ImportMediaTests()
    {
        _source = Directory.CreateDirectory(Path.Combine(_outside, "export")).FullName;
        Directory.CreateDirectory(Path.Combine(_source, "photos"));
        File.WriteAllText(Path.Combine(_source, "photos", "wedding photo.jpg"), "jpeg-bytes");
        _secret = Path.Combine(_outside, "id_rsa");
        File.WriteAllText(_secret, "secret");
    }

    public void Dispose() => Directory.Delete(_outside, recursive: true);

    [Fact]
    public void AFolderSource_OpensAFileItNamesRelativeToItsFolder()
    {
        using var stream = new FolderImportMedia(_source).Open("photos/wedding%20photo.jpg");

        Assert.NotNull(stream);
        Assert.Equal("jpeg-bytes", new StreamReader(stream).ReadToEnd());
    }

    [Fact]
    public void AFolderSource_NeverOpensAFileOutsideItsFolder()
    {
        var media = new FolderImportMedia(_source);
        var refused = new List<string> { "../id_rsa", _secret, new Uri(_secret).AbsoluteUri };
        if (OperatingSystem.IsWindows()) refused.Add(@"\\localhost\" + _secret[0] + "$" + _secret[2..]);

        Assert.All(refused, payload => Assert.Null(media.Open(payload)));
    }
}
