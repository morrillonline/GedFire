using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Apply;
using GedCore.Validate.Evidence;

namespace GedFire.Mcp;

/// <summary>One evidence diagnostic on a finding: its code, severity and message, as check_plausibility reports it.</summary>
public sealed record FindingWarning(string Code, string Severity, string Message);

/// <summary>
/// The evidence checks of check_plausibility that one finding's own draft and record decide, run on that finding alone:
/// its compiled changeset is applied to the document in memory and checked with this finding and those it cites supplied.
/// </summary>
/// <param name="documentPath">The GEDCOM the changeset is dry-run against; never written.</param>
/// <param name="records">The record of each finding that holds one, by id.</param>
public sealed class FindingEvidence(string documentPath, EvidenceOptions options, IReadOnlyDictionary<string, JsonElement> records)
{
    /// <summary>The codes a finding alone decides: a birth from a later record, QUAY 0 alone, unstated values, derived dates.</summary>
    public static readonly IReadOnlySet<string> Codes = new HashSet<string>(StringComparer.Ordinal)
    {
        "GEN511", "GEN521", "GEN531", "GEN532", "GEN533", "GEN571", "GEN572", "GEN573",
    };

    /// <param name="changeset">The changeset draft_changeset compiles from <paramref name="finding"/>.</param>
    public IReadOnlyList<FindingWarning> Check(JsonObject changeset, CitedFindings finding)
    {
        string json = changeset.ToJsonString();
        if (Changeset.Read(json).Changeset is not { } parsed) return [];
        int[] items = [.. parsed.Items.Select(i => i.Number)];
        var result = ChangesetApplier.Run(documentPath, parsed, items, dryRun: true);

        var supplied = finding.Cited.Prepend(finding.Finding)
            .Select(f => new EvidenceFinding(f.Id, f.Extract, records.TryGetValue(f.Id, out var record) ? FindingRecord.Read(record) : null))
            .ToList();
        var request = new EvidenceRequest(result, parsed, json, items) { Findings = supplied, Options = options };
        return [.. EvidenceChecker.Check(request)
            .Where(d => Codes.Contains(d.Code))
            .Select(d => new FindingWarning(d.Code, d.Severity.ToString(), d.Message))];
    }
}
