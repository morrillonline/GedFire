using GedFire;

namespace GedCore.Tests;

public sealed class ToolPathsTests : IDisposable
{
    readonly string _outside = Directory.CreateTempSubdirectory("gedfire-paths-").FullName;
    readonly string _root;
    readonly string _gedcom;
    readonly ToolPaths _paths;

    public ToolPathsTests()
    {
        _root = Directory.CreateDirectory(Path.Combine(_outside, "tree")).FullName;
        Directory.CreateDirectory(Path.Combine(_root, "research"));
        _gedcom = Path.Combine(_root, "master.ged");
        File.WriteAllText(_gedcom, "0 HEAD\n0 TRLR\n");
        _paths = new ToolPaths(_gedcom);
    }

    public void Dispose()
    {
        // A junction is removed as a link, so the folder it points at survives the recursive delete below it.
        foreach (var link in new DirectoryInfo(_root).EnumerateDirectories().Where(d => d.LinkTarget is not null)) link.Delete();
        Directory.Delete(_outside, recursive: true);
    }

    [Fact]
    public void AFileInsideTheGedcomsFolder_IsReadAndWritten()
    {
        string report = Path.Combine(_root, "research", "report.json");

        Assert.True(_paths.TryWrite(report, "reportPath", out string written, out _));
        Assert.True(_paths.TryRead(report, "findings", out string read, out _));
        Assert.Equal(CanonicalPath.Of(report), written);
        Assert.Equal(written, read);
    }

    [Theory]
    [InlineData("elsewhere.json")]
    [InlineData("tree/../elsewhere.json")]
    [InlineData("tree2/report.json")]
    public void APathOutsideTheGedcomsFolder_IsRefused(string relative)
    {
        string path = Path.Combine(_outside, relative);

        Assert.False(_paths.TryWrite(path, "reportPath", out _, out string? error));
        Assert.Contains("is outside", error);
        Assert.False(_paths.TryRead(path, "findings", out _, out _));
    }

    [Fact]
    public void TheGedcom_IsReadButNeverWritten_InAnySpelling()
    {
        Assert.True(_paths.TryRead(_gedcom, "sourcePath", out _, out _));
        var spellings = new List<string> { _gedcom, Path.Combine(_root, "research", "..", "master.ged") };
        // Only where the file system ignores case is the upper-case path the same file.
        if (!OperatingSystem.IsLinux()) spellings.Add(_gedcom.ToUpperInvariant());
        foreach (string spelling in spellings)
        {
            Assert.False(_paths.TryWrite(spelling, "reportPath", out _, out string? error, extension: null));
            Assert.Contains("is the GEDCOM file itself", error);
        }
    }

    [Fact]
    public void AnOutputThatIsNotJson_IsRefused_UnlessTheCallerNamesItsOwnExtension()
    {
        string startup = Path.Combine(_root, "startup.cmd");

        Assert.False(_paths.TryWrite(startup, "outPath", out _, out string? error));
        Assert.Contains("must be a .json file", error);
        Assert.True(_paths.TryWrite(Path.Combine(_root, "proposal.md"), "proposal", out _, out _, extension: ".md"));
    }

    [Theory]
    [InlineData(@"\\attacker\share\x.json", "a network or device path")]
    [InlineData("//attacker/share/x.json", "a network or device path")]
    [InlineData(@"\/attacker\share\x.json", "a network or device path")]
    [InlineData(@"/\attacker/share/x.json", "a network or device path")]
    [InlineData(@"  \/.\pipe\name", "a network or device path")]
    [InlineData("file://attacker/share/x.json", "a URI")]
    [InlineData("file:///etc/passwd", "a URI")]
    [InlineData("research/*.json", "a wildcard")]
    public void ANetworkDeviceOrUriPath_IsRefusedBeforeItIsOpened(string path, string reason)
    {
        Assert.False(_paths.TryRead(path, "findings", out _, out string? error));
        Assert.Contains(reason, error);
    }

    [Fact]
    public void AWindowsDevicePrefixOrAlternateStream_IsRefused()
    {
        if (!OperatingSystem.IsWindows()) return;

        Assert.False(_paths.TryWrite(@"\\?\" + _gedcom, "reportPath", out _, out _, extension: null));
        Assert.False(_paths.TryWrite(@"\\localhost\C$\" + _gedcom[3..], "reportPath", out _, out _, extension: null));
        Assert.False(_paths.TryWrite(_gedcom + "::$DATA", "reportPath", out _, out string? error, extension: null));
        Assert.Contains("alternate data stream", error);
    }

    [Fact]
    public void ALinkInsideTheFolderThatLeadsOutOfIt_IsRefused()
    {
        string link = Path.Combine(_root, "escape");
        if (!TryLinkFolder(link, _outside))
        {
            Assert.False(OperatingSystem.IsWindows(), "a junction needs no privilege, so Windows always tests this");
            return;
        }

        Assert.False(_paths.TryWrite(Path.Combine(link, "x.json"), "reportPath", out _, out string? error));
        Assert.Contains("is outside", error);
    }

    // A symbolic link needs a privilege Windows may not grant; a junction, which links folders alike, does not.
    static bool TryLinkFolder(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!OperatingSystem.IsWindows()) return false;
            using var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                "cmd.exe", ["/c", "mklink", "/J", link, target]) { RedirectStandardOutput = true, UseShellExecute = false })!;
            mklink.WaitForExit();
            return Directory.Exists(link);
        }
    }

    [Fact]
    public void ALinkToTheGedcom_IsRefusedAsTheGedcom()
    {
        string link = Path.Combine(_root, "alias.json");
        try
        {
            File.CreateSymbolicLink(link, _gedcom);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }

        Assert.False(_paths.TryWrite(link, "reportPath", out _, out string? error));
        Assert.Contains("is the GEDCOM file itself", error);
    }

    [Fact]
    public void ABlankPath_IsRefusedByFieldName()
    {
        Assert.False(_paths.TryRead("  ", "findings", out _, out string? error));
        Assert.Equal("findings must not be blank.", error);
    }

    [Fact]
    public void TheOverwriteGuard_SeesThroughADevicePrefix()
    {
        if (!OperatingSystem.IsWindows()) return;

        Assert.NotNull(GedcomOverwriteGuard.Refusal(@"\\?\" + _gedcom, "--output", _gedcom));
    }
}
