using GedFire.Cli;

namespace GedCore.Tests;

public class McpInputTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("gedfire-mcp-input-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    static Func<string, string?> ProjectDir(string? value) =>
        name => name == "CLAUDE_PROJECT_DIR" ? value : null;

    [Fact]
    public void GivenInput_IsUsedAndTheProjectDirIgnored()
    {
        var resolved = McpInput.Resolve("family.ged", ProjectDir(_dir));

        Assert.Equal("family.ged", resolved.Path);
        Assert.Null(resolved.Error);
    }

    [Fact]
    public void WithoutInput_ServesMasterGedInTheProjectDir()
    {
        var resolved = McpInput.Resolve(null, ProjectDir(_dir));

        Assert.Equal(Path.Combine(_dir, "master.ged"), resolved.Path);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void WithoutInputOrProjectDir_IsRefusedWithTheUsage(string? projectDir)
    {
        var resolved = McpInput.Resolve(null, ProjectDir(projectDir));

        Assert.Null(resolved.Path);
        Assert.True(resolved.NeedsUsage);
        Assert.Equal("--input was not given and CLAUDE_PROJECT_DIR is not set.", resolved.Error);
    }

    [Fact]
    public void RelativeProjectDir_IsRefusedNamingTheVariableAndValue()
    {
        var resolved = McpInput.Resolve(null, ProjectDir(Path.Combine("relative", "path")));

        Assert.Null(resolved.Path);
        Assert.False(resolved.NeedsUsage);
        Assert.Contains("CLAUDE_PROJECT_DIR", resolved.Error);
        Assert.Contains(Path.Combine("relative", "path"), resolved.Error);
    }

    [Fact]
    public void MissingProjectDir_IsRefusedNamingTheVariableAndValue()
    {
        string missing = Path.Combine(_dir, "no-such-folder");

        var resolved = McpInput.Resolve(null, ProjectDir(missing));

        Assert.Null(resolved.Path);
        Assert.Contains("CLAUDE_PROJECT_DIR", resolved.Error);
        Assert.Contains(missing, resolved.Error);
    }
}
