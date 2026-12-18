using System.Text.Json;
using GedCore;
using GedCore.Apply;
using GedCore.Points;
using GedCore.Policy;
using GedCore.Validate.Evidence;
using GedFire.TargetSelection;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// draft_changeset's check: what validate_changeset and check_plausibility say
// of a changeset just drafted, from one dry run of it against the document,
// so drafting, validating and checking a changeset take one call. The two
// tools stay as they are, for the reviewer's re-check and for apply.
// ---------------------------------------------------------------------------

/// <summary>What check: true asks of each drafted changeset: the cards to price, within the study's scope.</summary>
sealed record DraftCheckRequest(IReadOnlyList<PointsCard>? Cards, ICardScope? Scope)
{
    /// <summary>True with <paramref name="request"/> null when no check was asked for; false with an error naming the argument.</summary>
    public static bool TryRead(DraftChangesetArguments arguments, ToolPaths paths, out DraftCheckRequest? request, out string? error)
    {
        request = null;
        if (!ToolArguments.TryReadOptionalBool(arguments.Check, "check", out bool check, out error)) return false;
        if (!ArgumentFile.TryResolve(arguments.Cards, "cards", arguments.CardsPath, "cardsPath", paths, out var cards, out error)) return false;
        if (!PointsCardReader.TryRead(cards, out var cardList, out error)) return false;
        if (!StudyScopeArgument.TryRead(arguments.StudySurnames, out var scope, out error)) return false;

        if (scope is not null && cardList is null) error = $"{StudyScopeArgument.Name} needs cards or cardsPath: it scopes the points preview.";
        else if (cardList is not null && !check) error = "cards and cardsPath need check: true: the check prices them against each changeset.";
        if (error is not null) return false;

        if (check) request = new DraftCheckRequest(cardList, scope);
        return true;
    }

    /// <summary>The cards priced against one person's changeset: those dealt for that person.</summary>
    public DraftCheckRequest For(string target) => this with { Cards = Cards is null ? null : [.. Cards.Where(c => c.Xref == target)] };

    /// <summary>The cards dealt for none of <paramref name="targets"/>, which no changeset of the call is priced against.</summary>
    public IReadOnlyList<PointsCard> Unplaced(IReadOnlyCollection<string> targets) => [.. (Cards ?? []).Where(c => !targets.Contains(c.Xref))];
}

sealed class ChangesetCheck(string documentPath, ChangesetPolicy? policy)
{
    /// <param name="json">The changeset exactly as drafted.</param>
    /// <param name="findings">The findings the changeset was drafted from and those it cites, for the evidence checks.</param>
    public ChangesetCheckDigest Run(string json, DraftCheckRequest request, IReadOnlyList<EvidenceFinding> findings, CancellationToken cancellationToken)
    {
        var reading = Changeset.Read(json);
        if (reading.Changeset is not { } changeset) return new ChangesetCheckDigest(false, [.. reading.Errors], []);

        var selected = new ChangesetRequest(json, changeset, [.. changeset.Items.Select(i => i.Number)]);
        var violations = ChangesetToolSupport.Violations(policy, selected, () => GedReader.ReadFile(documentPath));
        ApplyResult run;
        try
        {
            run = ChangesetApplier.Run(documentPath, changeset, selected.ItemNumbers, dryRun: true, cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ChangesetCheckDigest(false, [$"Could not open '{documentPath}': {ex.Message}"], []);
        }

        var validation = ChangesetToolSupport.Describe(run, violations, request.Cards, request.Scope);
        var options = policy?.EvidenceOptions ?? EvidenceOptions.None;
        return new ChangesetCheckDigest(validation.Success, validation.Errors, CheckPlausibilityTool.Diagnostics(run, selected, findings, options))
        {
            PointsPreview = validation.PointsPreview,
        };
    }
}
