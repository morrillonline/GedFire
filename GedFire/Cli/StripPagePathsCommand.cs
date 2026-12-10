using System.Text.Json;
using GedCore.Policy;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedFire.Cli;

// ---------------------------------------------------------------------------
// gedfire cleanup strip-page-paths: the CLI face of the strip_page_paths tool.
// Loads the policy file, calls the same tool class the server runs and prints
// its JSON result, so the CLI and MCP surfaces share one implementation.
// ---------------------------------------------------------------------------

public sealed class StripPagePathsCommand : OptionCommand
{
    public override string Name => "strip-page-paths";

    protected override string Usage =>
        "Usage: gedfire cleanup strip-page-paths --input <ged> --policy <json> --out <changeset.json> [--report <report.json>]";

    protected override IReadOnlyCollection<string> ValueOptions => ["--input", "--policy", "--out", "--report"];

    protected override IReadOnlyCollection<string> RequiredOptions => ["--input", "--policy", "--out"];

    protected override async Task<int> ExecuteAsync(CommandLine commandLine, CommandContext context)
    {
        string input = commandLine.Require("--input");
        string policyPath = commandLine.Require("--policy");
        if (context.FileMissing(input) || context.FileMissing(policyPath)) return 1;

        ChangesetPolicy policy;
        try
        {
            using var stream = File.OpenRead(policyPath);
            policy = ChangesetPolicy.Load(stream);
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            return context.Fail($"Failed to load policy {policyPath}: {ex.Message}");
        }

        var arguments = new StripPagePathsArguments(Element(commandLine.Require("--out")), Element(commandLine.Value("--report")));
        var result = await new StripPagePathsTool(Path.GetFullPath(input), new ToolGate(), policy)
            .HandleAsync(arguments, CancellationToken.None).ConfigureAwait(false);

        string text = ((TextContentBlock)result.Content[0]).Text;
        if (result.IsError is true) return context.Fail(text);
        context.Out.WriteLine(text);
        return 0;
    }

    static JsonElement Element(string? value) => value is null ? default : JsonSerializer.SerializeToElement(value);
}
