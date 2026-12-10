using GedCore.Apply;
using GedFire.Cli;

namespace GedCore.Tests;

public class CleanupCommandTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("gedfire-cleanup-command-tests-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    static Task<int> Run(CommandContext context, params string[] args) => new CleanupCommand().RunAsync(args, context);

    [Fact]
    public async Task StripFindingQuotations_WritesTheChangesetAndPrintsTheResult()
    {
        string ged = Path.Combine(_dir, "family.ged");
        File.WriteAllText(ged, StripFindingQuotationsToolTests.Ged.ReplaceLineEndings("\n") + "\n");
        string findings = Directory.CreateDirectory(Path.Combine(_dir, "findings")).FullName;
        File.WriteAllText(Path.Combine(findings, "F-104.json"), StripFindingQuotationsToolTests.FindingFile);
        string outPath = Path.Combine(_dir, "strip.json");
        var output = new StringWriter();

        int exit = await Run(new CommandContext(output, new StringWriter()),
            "strip-finding-quotations", "--input", ged, "--findings", findings, "--out", outPath, "--min-length", "5");

        Assert.Equal(0, exit);
        Assert.Contains("\"stripped\":1", output.ToString());
        Assert.Single(Changeset.LoadFile(outPath).Items);
    }

    [Fact]
    public async Task StripPagePaths_ReadsThePolicy_WritesTheChangesetAndPrintsTheResult()
    {
        string ged = Path.Combine(_dir, "family.ged");
        File.WriteAllText(ged, StripPagePathsToolTests.Ged.ReplaceLineEndings("\n") + "\n");
        string policy = Path.Combine(_dir, "policy.json");
        File.WriteAllText(policy, StripPagePathsToolTests.PolicyJson);
        string outPath = Path.Combine(_dir, "pages.json");
        var output = new StringWriter();

        int exit = await Run(new CommandContext(output, new StringWriter()),
            "strip-page-paths", "--input", ged, "--policy", policy, "--out", outPath);

        Assert.Equal(0, exit);
        Assert.Contains("\"rewritten\":1", output.ToString());
        Assert.Single(Changeset.LoadFile(outPath).Items);
    }

    [Theory]
    [InlineData]
    [InlineData("no-such-task")]
    public async Task AMissingOrUnknownTask_PrintsTheUsage(params string[] args)
    {
        var error = new StringWriter();

        int exit = await Run(new CommandContext(new StringWriter(), error), args);

        Assert.Equal(1, exit);
        Assert.Contains("gedfire cleanup strip-finding-quotations", error.ToString());
        Assert.Contains("gedfire cleanup strip-page-paths", error.ToString());
    }

    [Fact]
    public async Task ANegativeMinimumLength_IsRefused()
    {
        string ged = Path.Combine(_dir, "family.ged");
        File.WriteAllText(ged, "0 HEAD\n1 GEDC\n2 VERS 7.0\n0 TRLR\n");
        var error = new StringWriter();

        int exit = await Run(new CommandContext(new StringWriter(), error),
            "strip-finding-quotations", "--input", ged, "--findings", _dir, "--out", Path.Combine(_dir, "x.json"), "--min-length", "-1");

        Assert.Equal(1, exit);
        Assert.Contains("--min-length must be a whole number", error.ToString());
    }
}
