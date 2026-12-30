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
    /// <summary>The changeset's text with its handles written out, as read against the contract.</summary>
    public ChangesetFile Read(string text) => ChangesetFile.Read(text, documentPath);

    public ValidationRun Check(string name, string json, PriorChangesets after, CancellationToken cancellationToken)
    {
        var reading = Changeset.Read(json);
        if (reading.Changeset is not { } changeset)
            return new([$"{name} is not a readable changeset: {string.Join("; ", reading.Errors)}"], null);

        var errors = (policy?.Check(json, document: ChangesetToolSupport.PolicyDocument(() => after.DocumentAfter(documentPath, cancellationToken))) ?? []).ToList();
        ApplyResult? run = null;
        try
        {
            var request = new ChangesetRequest(json, changeset, [.. changeset.Items.Select(i => i.Number)]);
            run = after.DryRun(documentPath, request, cancellationToken);
            errors.AddRange(run.Errors);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add($"Could not open '{documentPath}': {ex.Message}");
        }
        return new([.. errors.Select(e => $"{name}: {e}")], run);
    }
}

/// <summary>What the check found, and the dry run it made; null when the changeset never ran.</summary>
sealed record ValidationRun(IReadOnlyList<string> Errors, ApplyResult? Run);
