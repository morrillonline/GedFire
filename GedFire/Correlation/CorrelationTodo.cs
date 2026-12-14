namespace GedFire.Correlation;

/// <summary>Something only the agent can settle before correlate_finding applies an entry; <see cref="Code"/> is one of <see cref="TodoCodes"/>.</summary>
public sealed record CorrelationTodo(string Code, string Message);

/// <summary>The stable codes of draft_correlation's to-dos, so a caller can count them.</summary>
public static class TodoCodes
{
    public const string ConfirmBinding = "confirm-binding";
    public const string UnlinkedPlaceholder = "unlinked-placeholder";
    public const string UnboundPlaceholder = "unbound-placeholder";
    public const string OutOfScopeParent = "out-of-scope-parent";
    public const string UnexcludedRival = "unexcluded-rival";
    public const string NoAnchor = "no-anchor";
    public const string VerdictNotSingle = "verdict-not-single";
    public const string NoFocus = "no-focus";
    public const string SurveyLeader = "survey-leader";
    public const string OpenGap = "open-gap";
    public const string TreeConflict = "tree-conflict";
    public const string FindingConflict = "finding-conflict";
    public const string MarriedName = "married-name";
    public const string SamePerson = "same-person";

    public static readonly IReadOnlyList<string> All =
        [ConfirmBinding, UnlinkedPlaceholder, UnboundPlaceholder, OutOfScopeParent, UnexcludedRival, NoAnchor, VerdictNotSingle,
         NoFocus, SurveyLeader, OpenGap, TreeConflict, FindingConflict, MarriedName, SamePerson];
}
