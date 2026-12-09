namespace GedFire.Cli;

// Routes "gedfire cleanup <task>" to the task's own command; each cleanup is a one-time migration of the tree.
public sealed class CleanupCommand : ICliCommand
{
    const string Usage = "Usage: gedfire cleanup strip-finding-quotations --input <ged> --findings <dir> --out <changeset.json> [--report <report.json>] [--min-length <n>]";

    static readonly IReadOnlyDictionary<string, ICliCommand> Tasks =
        new ICliCommand[] { new StripFindingQuotationsCommand() }.ToDictionary(c => c.Name, StringComparer.Ordinal);

    public string Name => "cleanup";

    public Task<int> RunAsync(string[] args, CommandContext context) =>
        args.Length > 0 && Tasks.TryGetValue(args[0], out var task)
            ? task.RunAsync(args[1..], context)
            : Task.FromResult(context.Fail(Usage));
}
