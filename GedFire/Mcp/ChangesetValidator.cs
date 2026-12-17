using System.Text.Json;
using GedCore.Apply;
using GedCore.Policy;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// Checks a finished changeset the way validate_changeset does: it must parse,
// satisfy the policy, and dry-run cleanly against the bound document as it
// stands after the earlier changesets. Every error names the file, so a caller
// presenting several changesets can tell which one to send back to drafting.
// ---------------------------------------------------------------------------

sealed class ChangesetValidator(string documentPath, ChangesetPolicy? policy)
{
    public IReadOnlyList<string> Check(string name, string json, PriorChangesets after, CancellationToken cancellationToken)
    {
        var reading = Changeset.Read(json);
        if (reading.Changeset is not { } changeset)
            return [$"{name} is not a readable changeset: {string.Join("; ", reading.Errors)}"];

        var errors = (policy?.Check(json, document: ChangesetToolSupport.PolicyDocument(() => after.DocumentAfter(documentPath, cancellationToken))) ?? []).ToList();
        try
        {
            var request = new ChangesetRequest(json, changeset, [.. changeset.Items.Select(i => i.Number)]);
            var result = after.DryRun(documentPath, request, cancellationToken);
            errors.AddRange(result.Errors);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add($"Could not open '{documentPath}': {ex.Message}");
        }
        return [.. errors.Select(e => $"{name}: {e}")];
    }
}
