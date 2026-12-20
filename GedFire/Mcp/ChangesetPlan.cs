using System.Text.Json;
using GedCore.Apply;
using GedCore.Ged70;
using GedCore.Policy;
using ModelContextProtocol.Protocol;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// apply_changeset's plan: approved changesets applied in order, each to the
// document the ones before it left, all in memory under one write lock. The
// GEDCOM is written once, only when every entry applied; then each entry's
// findings are marked consumed and its report written. A failure writes
// nothing: no GEDCOM, no report, no mark.
// ---------------------------------------------------------------------------

sealed class ChangesetPlan
{
    public const string SchemaJson = $$"""
        {
          "type": "array",
          "minItems": 1,
          "description": "Approved changesets to apply in this order, each to the document as the ones before it leave it. The GEDCOM is written once, only when every entry applies; the first entry that fails stops the plan and nothing is written. Give plan, or changesetPath and items, not both.",
          "items": {
            "type": "object",
            "additionalProperties": false,
            "properties": {
              "changesetPath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "Path to the changeset file." },
              "items": { "type": "string", "minLength": 1, "pattern": "^(all|[0-9]+(,[0-9]+)*)$", "description": "Which of its items to apply: \"all\" or a comma-separated list of item numbers." },
              "reportPath": { "type": "string", "minLength": 1, "pattern": "\\S", "description": "Write this entry's full result here, in the shape a single apply writes, once the plan has been written. The folder must exist; refused when it is the GEDCOM file, when another entry names it, or when it exists unless overwrite is true." },
              "findingPaths": {{ConsumedFindings.SchemaJson}}
            },
            "required": ["changesetPath", "items"]
          }
        }
        """;

    sealed record Entry(int Index, string Path, string Items, ChangesetRequest Request, ReportRequest? Report, ConsumedFindings? Findings)
    {
        public string Label => $"plan[{Index}] {Path}";
    }

    readonly IReadOnlyList<Entry> _entries;

    ChangesetPlan(IReadOnlyList<Entry> entries) => _entries = entries;

    /// <summary>Reads every entry before anything is applied: each changeset, its items, its report path and its finding files must hold.</summary>
    public static bool TryRead(
        JsonElement plan, JsonElement overwrite, JsonElement verbose, ToolPaths paths, out ChangesetPlan? read, out string? error)
    {
        read = null;
        if (plan.ValueKind != JsonValueKind.Array || plan.GetArrayLength() == 0)
        {
            error = "plan must be a non-empty array of {changesetPath, items, reportPath?, findingPaths?}.";
            return false;
        }

        var entries = new List<Entry>();
        foreach (var (element, index) in plan.EnumerateArray().Select((e, i) => (e, i)))
        {
            if (!TryReadEntry(element, index, overwrite, verbose, paths, out var entry, out error)) return false;
            entries.Add(entry!);
        }
        if (entries.Where(e => e.Report is not null).GroupBy(e => e.Report!.FullPath, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(g => g.Count() > 1) is { } shared)
        {
            error = $"plan entries {string.Join(" and ", shared.Select(e => e.Index))} name one reportPath, {shared.Key}; give each its own.";
            return false;
        }
        read = new ChangesetPlan(entries);
        error = null;
        return true;
    }

    static readonly string[] Fields = ["changesetPath", "items", "reportPath", "findingPaths"];

    static bool TryReadEntry(
        JsonElement element, int index, JsonElement overwrite, JsonElement verbose, ToolPaths paths, out Entry? entry, out string? error)
    {
        entry = null;
        string at = $"plan[{index}]";
        if (element.ValueKind != JsonValueKind.Object || Text(element, "changesetPath") is not { } path || Text(element, "items") is not { } items
            || element.EnumerateObject().Any(p => !Fields.Contains(p.Name)))
        {
            error = $"{at} must be an object with changesetPath and items strings, and optional reportPath and findingPaths.";
            return false;
        }
        if (!paths.TryRead(path, $"{at}.changesetPath", out string fullPath, out error)) return false;
        if (!ChangesetRequest.TryRead(fullPath, items, out var request, out string? loadError))
        {
            error = $"{at}: {loadError}";
            return false;
        }
        var reportPath = element.TryGetProperty("reportPath", out var given) ? given : default;
        if (!ReportFile.TryRead(reportPath, overwrite, verbose, paths, out var report, out error, $"{at}.reportPath")) return false;
        var findingPaths = element.TryGetProperty("findingPaths", out var named) ? named : default;
        if (!ConsumedFindings.TryRead(findingPaths, $"{at}.findingPaths", paths, path, request!.Json, Text(element, "reportPath"), out var findings, out error))
            return false;
        entry = new Entry(index, path, items, request, report, findings);
        return true;
    }

    static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Applies every entry, in order, and writes the GEDCOM once; nothing is written when one fails.</summary>
    /// <param name="earned">Asks each entry's result for the cards it earns, against the document as the entries before it leave it.</param>
    public CallToolResult Apply(string gedcomPath, ChangesetPolicy? policy, DateOnly on, CancellationToken cancellationToken, EarnedRequest? earned = null)
    {
        var log = new List<string>();
        var applied = new List<(Entry Entry, ApplyResult Result)>();
        try
        {
            using var file = LockedGedcomFile.Open(gedcomPath, cancellationToken);
            byte[] document = file.ReadAllBytes();
            bool changed = false;
            foreach (var entry in _entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var current = document;
                var violations = ChangesetToolSupport.Violations(policy, entry.Request, () => Ged70Parser.Read(new MemoryStream(current)));
                if (violations.Count > 0) return Failed(log, entry, violations);

                var result = ChangesetApplier.Run(document, entry.Request.Changeset, entry.Request.ItemNumbers, dryRun: false, cancellationToken: cancellationToken);
                if (!result.Success) return Failed(log, entry, result.Errors);
                if (result.OutputBytes is { } output)
                {
                    document = output;
                    changed = true;
                }
                log.Add($"{entry.Label} (items {entry.Items}): applied");
                applied.Add((entry, result));
            }
            if (changed) file.Replace(document);
            log.Add(changed ? "plan written" : "no changes; file untouched");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return CallToolResults.Error($"Could not write '{gedcomPath}': {ex.Message} Nothing was written.");
        }

        var marked = Mark(applied.Select(a => a.Entry).ToList(), on, log);
        var results = applied.Select(a => Report(a.Entry, a.Result, marked, earned)).ToList();
        var deltas = applied.SelectMany(a => a.Result.Deltas).GroupBy(d => d.Key)
            .ToDictionary(g => g.Key, g => g.Sum(d => d.Value));
        return CallToolResults.Success(new PlanResult(true, log, [], deltas, results), CallToolResults.JsonOptions);
    }

    // Every entry's finding files, marked in apply order, or none.
    static bool Mark(IReadOnlyList<Entry> entries, DateOnly on, List<string> log)
    {
        var marks = entries.Where(e => e.Findings is not null).SelectMany(e => e.Findings!.Marks(on)).ToList();
        if (marks.Count == 0) return true;
        if (ConsumedFindings.MarkAll(marks) is not { } error) return true;
        log.Add(error);
        return false;
    }

    static PlanEntryResult Report(Entry entry, ApplyResult result, bool marked, EarnedRequest? earned)
    {
        var described = ChangesetToolSupport.Describe(result, [], null, null, earned);
        if (entry.Findings is { } findings) described = described with { FindingsMarked = marked ? findings.Paths : [] };
        return new PlanEntryResult(entry.Path, ChangesetToolSupport.Reported(described, entry.Request.ItemNumbers, entry.Report));
    }

    static CallToolResult Failed(List<string> log, Entry entry, IEnumerable<string> errors) =>
        CallToolResults.Success(
            new PlanResult(false, [.. log, $"{entry.Label}: failed; nothing was written"], [.. errors.Select(e => $"{entry.Label}: {e}")], [], []),
            CallToolResults.JsonOptions);
}

/// <summary>What a plan did: each entry's result, in order, in the shape a single apply returns.</summary>
public sealed record PlanResult(
    bool Success, IReadOnlyList<string> Log, IReadOnlyList<string> Errors, Dictionary<string, int> Deltas, IReadOnlyList<PlanEntryResult> Plan)
{
    /// <summary>A plan's reports are written per entry.</summary>
    public string? ReportWrittenTo => null;
}

/// <summary>One entry of an applied plan: its changeset and its result, or the digest of it when its report was written.</summary>
public sealed record PlanEntryResult(string ChangesetPath, object Result);
