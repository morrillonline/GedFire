using GedCore.Apply;

namespace GedCore.Tests;

/// <summary>
/// The escape/unescape helper shared by the Media changeset op and, later,
/// Subproject K's GEDZIP archive-path conversion.
/// </summary>
public class MediaPathsTests
{
    [Theory]
    [InlineData("media/photo.jpg", "media/photo.jpg")]
    [InlineData("media/wedding photo.jpg", "media/wedding%20photo.jpg")]
    [InlineData("media/félix.jpg", "media/f%C3%A9lix.jpg")]
    public void EscapeFilePath_PercentEscapesEachSegment_ButNotTheSlash(string logical, string escaped) =>
        Assert.Equal(escaped, MediaPaths.EscapeFilePath(logical));

    [Theory]
    [InlineData("media/photo.jpg")]
    [InlineData("media/wedding photo.jpg")]
    [InlineData("media/félix.jpg")]
    public void RoundTrips_ThroughEscapeThenUnescape(string logical) =>
        Assert.Equal(logical, MediaPaths.UnescapeFilePath(MediaPaths.EscapeFilePath(logical)));

    [Theory]
    [InlineData("http://example.org/photo.jpg")]
    [InlineData("https://example.org/photo with space.jpg")]
    public void AbsoluteUrls_PassThroughUnchangedInBothDirections(string url)
    {
        Assert.Equal(url, MediaPaths.EscapeFilePath(url));
        Assert.Equal(url, MediaPaths.UnescapeFilePath(url));
    }

    [Theory]
    [InlineData("media/photo.jpg", true)]
    [InlineData("media/../photo.jpg", true)]
    [InlineData("./media/photo.jpg", true)]
    [InlineData("media/../../photo.jpg", false)]
    [InlineData("../photo.jpg", false)]
    [InlineData("/etc/passwd", false)]
    [InlineData(@"\\attacker\share\x.jpg", false)]
    [InlineData("C:/Users/someone/x.jpg", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("", false)]
    public void IsContainedRelative_AcceptsOnlyAPathThatStaysInsideItsFolder(string path, bool contained) =>
        Assert.Equal(contained, MediaPaths.IsContainedRelative(path));

    [Fact]
    public void ResolveWithin_JoinsAContainedPayloadToTheFolder_AndRefusesTheRest()
    {
        string folder = Path.Combine(Path.GetTempPath(), "gedfire-media");

        Assert.Equal(Path.Combine(folder, "media", "wedding photo.jpg"), MediaPaths.ResolveWithin(folder, "media/wedding%20photo.jpg"));
        Assert.Null(MediaPaths.ResolveWithin(folder, "media/%2E%2E/%2E%2E/x.jpg"));
        Assert.Null(MediaPaths.ResolveWithin(folder, "https://example.org/photo.jpg"));
        Assert.Null(MediaPaths.ResolveWithin(folder, Path.Combine(folder, "media", "x.jpg")));
    }
}
