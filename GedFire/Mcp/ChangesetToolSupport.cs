using GedCore;
using GedCore.Apply;
using GedCore.Points;
using GedCore.Policy;
using GedFire.TargetSelection;
using ModelContextProtocol.Protocol;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// Shared schema and execution path for validate_changeset and
// apply_changeset: both take the same two arguments and differ only in
// dryRun (and apply_changeset's --read-only gate, applied by its own class
// before this runs). Both call ChangesetApplier.Run directly against the
// server's bound path rather than going through DocumentSession, for two
// reasons, not because DocumentSession's own snapshot could be stale (its
// lazy mtime/length check keeps it current as of any call):
//   1. wrong representation -- DocumentSnapshot.Model is a GedModel, the
//      denormalized model ModelBuilder builds for display/matching.
//      ChangesetApplier needs the raw GedDocument/GedRecord parse tree
//      (from Ged70Parser) to preserve exact structure and formatting for
//      its byte-stable round-trip check; there is no conversion between
//      the two.
//   2. ChangesetApplier holds the file's write lock from its initial read
//      straight through the replacement, so no other GedFire writer can
//      touch the file in between. Fetching a snapshot
//      first and writing separately later would reopen exactly the
//      time-of-check-to-time-of-use gap that locking exists to close.
// A successful apply_changeset write is picked up by DocumentSession's own
// staleness check (and the file watcher) on the next tool call, exactly
// like any other external edit.
// ---------------------------------------------------------------------------

static class ChangesetToolSupport
{
    /// <summary>
    /// Runs a changeset against the document. A changeset the contract refuses fails the result with the contract's
    /// errors, the same for both tools, before anything else is done. A <paramref name="policy"/> violation always fails the
    /// result; a mutating run is refused before anything is applied, while a dry run still reports
    /// the document's own errors beside the violations so the author sees every problem at once.
    /// A dry run is made against the document as it stands after <paramref name="after"/>.
    /// <paramref name="cards"/> are priced as select_targets dealt them, within <paramref name="scope"/> when given.
    /// <paramref name="earned"/> asks for every card the run earns.
    /// A successful apply's result passes through <paramref name="applied"/>, which may mark what it consumed.
    /// <paramref name="changesetFullPath"/> is already resolved by <see cref="ToolPaths"/>.
    /// </summary>
    public static CallToolResult Execute(
        string absoluteGedcomPath, string changesetFullPath, string items, bool dryRun,
        CancellationToken cancellationToken = default, ChangesetPolicy? policy = null,
        IReadOnlyList<PointsCard>? cards = null, ReportRequest? report = null, PriorChangesets? after = null,
        ICardScope? scope = null, Func<ChangesetResult, ChangesetResult>? applied = null, EarnedRequest? earned = null)
    {
        if (!ChangesetFile.TryRead(changesetFullPath, absoluteGedcomPath, out var file, out string? fileError))
            return CallToolResults.Error(fileError!);
        if (file!.Reading.Changeset is null)
        {
            var errors = file.Refusal(items, sound =>
            {
                var prior = after ?? PriorChangesets.None;
                var faults = Violations(policy, sound, () => prior.DocumentAfter(absoluteGedcomPath, cancellationToken));
                try { return faults.Concat(Run(absoluteGedcomPath, sound, dryRun: true, prior, cancellationToken).Errors); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return faults; }
            });
            return Respond(new ChangesetResult(false, [], [.. errors], [], [], []), [], report);
        }
        if (!ChangesetRequest.TrySelect(file, items, out var loaded, out string? itemsError))
            return CallToolResults.Error(itemsError!);
        var request = loaded!;

        after ??= PriorChangesets.None;
        var violations = Violations(policy, request, () => (dryRun ? after : PriorChangesets.None).DocumentAfter(absoluteGedcomPath, cancellationToken));
        if (violations.Count > 0 && !dryRun)
            return Respond(new ChangesetResult(false, [], [.. violations], [], [], []), request.ItemNumbers, report);

        ApplyResult result;
        try
        {
            result = Run(absoluteGedcomPath, request, dryRun, after, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return CallToolResults.Error($"Could not open '{absoluteGedcomPath}': {ex.Message}");
        }

        var described = Describe(result, violations, cards, scope, earned);
        return Respond(!dryRun && applied is not null ? applied(described) : described, request.ItemNumbers, report);
    }

    /// <summary>Every violation of <paramref name="policy"/> in the request's items, read against <paramref name="document"/> when a rule asks.</summary>
    internal static IReadOnlyList<string> Violations(ChangesetPolicy? policy, ChangesetRequest request, Func<GedDocument?> document) =>
        policy?.Check(request.Json, request.ItemNumbers.ToHashSet(), PolicyDocument(document)) ?? [];

    /// <summary>
    /// A run as the changeset tools report it: its violations ahead of its own errors, the cards it closes when cards are
    /// given, and the cards it earns when <paramref name="earned"/> asks.
    /// </summary>
    internal static ChangesetResult Describe(
        ApplyResult result, IReadOnlyList<string> violations, IReadOnlyList<PointsCard>? cards, ICardScope? scope,
        EarnedRequest? earned = null)
    {
        var mapped = Map(result, violations);
        var preview = cards is null ? null : CardScorer.Preview(cards, result.Changes, Deal(result, scope));
        if (preview is not null) mapped = mapped with { PointsPreview = preview };
        return earned is null ? mapped : mapped.WithEarned(mapped.Success ? Earned(result, earned, cards, preview) : []);
    }

    // A person the run has not written yet is named by the placeholder token the changeset gives them.
    static IReadOnlyList<EarnedCard> Earned(ApplyResult result, EarnedRequest earned, IReadOnlyList<PointsCard>? cards, PointsPreview? preview)
    {
        var found = EarnedCards.Find(result, earned.Scope, cards, preview);
        if (result.OutputBytes is not null) return found;
        var tokens = result.MintedInMemory.GroupBy(m => m.Value, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Key, StringComparer.Ordinal);
        return [.. found.Select(c => c.Renamed(tokens))];
    }

    // A run that changed nothing has no before and after to compare, and closes no card.
    static ICardDeal? Deal(ApplyResult result, ICardScope? scope) =>
        result is { Before: { } before, After: { } after } ? new DealComparison(before, after, scope) : null;

    // The document as the policy reads it, read only when a rule asks.
    // A document that cannot be read holds nothing here; the run that follows reports why.
    internal static DocumentHistory PolicyDocument(Func<GedDocument?> read) => new(() =>
    {
        try { return read(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    });

    // A dry run checks against the document as it will stand after the earlier changesets; an apply writes the document as it is.
    static ApplyResult Run(string gedcomPath, ChangesetRequest request, bool dryRun, PriorChangesets after, CancellationToken cancellationToken) =>
        dryRun
            ? after.DryRun(gedcomPath, request, cancellationToken)
            : ChangesetApplier.Run(gedcomPath, request.Changeset, request.ItemNumbers, dryRun: false, cancellationToken: cancellationToken);

    // The result is also written to the report file when one was asked for; a write that fails is noted in the log and
    // changes nothing else. A written report quiets the response to a digest of counts, unless verbose asks for both.
    static CallToolResult Respond(ChangesetResult result, IReadOnlyList<int> items, ReportRequest? report) =>
        CallToolResults.Success(Reported(result, items, report), CallToolResults.JsonOptions);

    /// <summary>The response for <paramref name="result"/>, written to its report file first when one was asked for.</summary>
    internal static object Reported(ChangesetResult result, IReadOnlyList<int> items, ReportRequest? report)
    {
        if (report is not null)
        {
            var reported = result with { ReportWrittenTo = report.FullPath };
            if (ReportFile.TryWrite(reported, report, out string? error))
                return report.Verbose ? reported : ChangesetRunDigest.Of(reported, items);
            result = result with { Log = [.. result.Log, $"report not written: {error}"] };
        }
        return result;
    }

    static ChangesetResult Map(ApplyResult result, IReadOnlyList<string> violations) =>
        new ChangesetResult(result.Success && violations.Count == 0, result.Log, [.. violations, .. result.Errors],
            result.Deltas, result.MintedXrefs, result.CopiedSources).WithStrip(result.QuotationStrip, result.PageStrip);
}
