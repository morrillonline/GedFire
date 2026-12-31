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

    /// <summary>Why a changeset the contract refuses is refused, its sound ops checked too; each error names it.</summary>
    public IReadOnlyList<string> Refused(string name, ChangesetFile file, PriorChangesets after, CancellationToken cancellationToken) =>
        [.. file.Refusal("all", sound => Faults(sound, after, cancellationToken).Errors)
            .Select(e => file.Sound is null ? $"{name} is not a readable changeset: {e}" : $"{name}: {e}")];

    public ValidationRun Check(string name, string json, PriorChangesets after, CancellationToken cancellationToken)
    {
        var reading = Changeset.Read(json);
        if (reading.Changeset is not { } changeset)
            return new([$"{name} is not a readable changeset: {string.Join("; ", reading.Errors)}"], null);

        var run = Faults(new ChangesetRequest(json, changeset, [.. changeset.Items.Select(i => i.Number)]), after, cancellationToken);
        return new([.. run.Errors.Select(e => $"{name}: {e}")], run.Run);
    }

    ValidationRun Faults(ChangesetRequest request, PriorChangesets after, CancellationToken cancellationToken)
    {
        var errors = (policy?.Check(request.Json, document: ChangesetToolSupport.PolicyDocument(() => after.DocumentAfter(documentPath, cancellationToken))) ?? []).ToList();
        ApplyResult? run = null;
        try
        {
            run = after.DryRun(documentPath, request, cancellationToken);
            errors.AddRange(run.Errors);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add($"Could not open '{documentPath}': {ex.Message}");
        }
        return new(errors, run);
    }
}

/// <summary>What the check found, and the dry run it made; null when the changeset never ran.</summary>
sealed record ValidationRun(IReadOnlyList<string> Errors, ApplyResult? Run);
