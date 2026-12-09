using System.Text.Json;
using GedFire.Mcp;
using ModelContextProtocol.Protocol;

namespace GedFire.Cli;

// ---------------------------------------------------------------------------
// gedfire cleanup strip-finding-quotations: the CLI face of the
// strip_finding_quotations tool. Calls the same tool class the server runs and
// prints its JSON result, so the CLI and MCP surfaces share one implementation.
// ---------------------------------------------------------------------------

public sealed class StripFindingQuotationsCommand : OptionCommand
{
    public override string Name => "strip-finding-quotations";

    protected override string Usage =>
        "Usage: gedfire cleanup strip-finding-quotations --input <ged> --findings <dir> --out <changeset.json> [--report <report.json>] [--min-length <n>]";

    protected override IReadOnlyCollection<string> ValueOptions => ["--input", "--findings", "--out", "--report", "--min-length"];

    protected override IReadOnlyCollection<string> RequiredOptions => ["--input", "--findings", "--out"];

    protected override async Task<int> ExecuteAsync(CommandLine commandLine, CommandContext context)
    {
        string input = commandLine.Require("--input");
        if (context.FileMissing(input)) return 1;
        int? minLength = null;
        if (commandLine.Value("--min-length") is { } given)
        {
            if (!int.TryParse(given, out int length) || length < 0)
                return context.Fail($"--min-length must be a whole number of characters, got: {given}");
            minLength = length;
        }

        var arguments = new StripFindingQuotationsArguments(
            Element(commandLine.Require("--findings")), Element(commandLine.Require("--out")),
            Element(commandLine.Value("--report")), minLength is { } n ? JsonSerializer.SerializeToElement(n) : default);
        var result = await new StripFindingQuotationsTool(Path.GetFullPath(input), new ToolGate())
            .HandleAsync(arguments, CancellationToken.None).ConfigureAwait(false);

        string text = ((TextContentBlock)result.Content[0]).Text;
        if (result.IsError is true) return context.Fail(text);
        context.Out.WriteLine(text);
        return 0;
    }

    static JsonElement Element(string? value) => value is null ? default : JsonSerializer.SerializeToElement(value);
}
