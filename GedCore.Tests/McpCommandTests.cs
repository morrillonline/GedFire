using GedFire.Cli;

namespace GedCore.Tests;

public class McpCommandTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("gedfire-mcp-command-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    static async Task<(int ExitCode, string Stdout, string Stderr)> Run(string? projectDir, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var command = new McpCommand(name => name == "CLAUDE_PROJECT_DIR" ? projectDir : null);
        int exitCode = await command.RunAsync(args, new CommandContext(output, error));
        return (exitCode, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task WithoutInputOrProjectDir_PrintsTheUsageAndTheReason()
    {
        var (exitCode, stdout, stderr) = await Run(null);

        Assert.Equal(1, exitCode);
        Assert.Equal("", stdout);
        Assert.Equal(
            "Usage: gedfire mcp [--input <ged>] [--policy <json>] [--read-only]" + Environment.NewLine +
            "--input was not given and CLAUDE_PROJECT_DIR is not set." + Environment.NewLine,
            stderr);
    }

    [Fact]
    public async Task MissingProjectDir_IsRefusedAndNothingIsCreated()
    {
        string missing = Path.Combine(_dir, "no-such-folder");

        var (exitCode, _, stderr) = await Run(missing);

        Assert.Equal(1, exitCode);
        Assert.Contains($"CLAUDE_PROJECT_DIR names no existing folder: {missing}", stderr);
        Assert.False(Directory.Exists(missing));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_dir));
    }

    [Fact]
    public async Task RelativeProjectDir_IsRefused()
    {
        var (exitCode, _, stderr) = await Run("relative");

        Assert.Equal(1, exitCode);
        Assert.Contains("CLAUDE_PROJECT_DIR must be an absolute path to a folder: relative", stderr);
    }

    [Fact]
    public async Task ProjectDirUnderReadOnly_WithNoMasterGed_IsRefusedAndNothingIsWritten()
    {
        var (exitCode, _, stderr) = await Run(_dir, "--read-only");

        Assert.Equal(1, exitCode);
        Assert.Contains(Path.Combine(_dir, "master.ged"), stderr);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_dir));
    }
}
