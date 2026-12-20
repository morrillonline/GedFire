using System.Text.Json;
using GedFire.TargetSelection;

namespace GedFire.Mcp;

/// <summary>What earned: true asks of a changeset run: every card it earns, within the study's scope (null: every card).</summary>
sealed record EarnedRequest(ICardScope? Scope);

/// <summary>
/// Reads validate_changeset's and apply_changeset's earned argument with the study's scope: studySurnames or scopeXrefs.
/// scopeXrefs scopes only the earned cards; studySurnames also scopes validate_changeset's points preview.
/// </summary>
static class EarnedArgument
{
    public const string Name = "earned";

    /// <param name="cardsGiven">Whether the call prices cards, which studySurnames scopes too; null for a tool that takes no cards.</param>
    /// <param name="earned">The request, or null when earned is not true.</param>
    /// <param name="studyScope">The surname study's scope, for the points preview; null without studySurnames.</param>
    public static bool TryRead(
        JsonElement earnedArgument, JsonElement studySurnames, JsonElement scopeXrefs, bool? cardsGiven,
        out EarnedRequest? earned, out ICardScope? studyScope, out string? error)
    {
        earned = null;
        studyScope = null;
        if (!ToolArguments.TryReadOptionalBool(earnedArgument, Name, out bool wanted, out error)) return false;
        if (!StudyScopeArgument.TryReadEither(studySurnames, scopeXrefs, out var scope, out error)) return false;

        if (scope is PeopleScope && !wanted)
            error = $"{StudyScopeArgument.PeopleName} needs {Name}: true: it scopes the earned cards.";
        else if (scope is StudyScope && !wanted && cardsGiven != true)
            error = cardsGiven is null
                ? $"{StudyScopeArgument.Name} needs {Name}: true: it scopes the earned cards."
                : $"{StudyScopeArgument.Name} needs cards, cardsPath or {Name}: true: it scopes the points preview and the earned cards.";
        if (error is not null) return false;

        earned = wanted ? new EarnedRequest(scope) : null;
        studyScope = scope as StudyScope;
        return true;
    }
}
