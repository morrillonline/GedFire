using GedCore.Validate.Plausibility;

namespace GedCore.Validate;

/// <summary>
/// Genealogical plausibility checks (GEN1xx date/age/order, GEN3xx identity/topology, GEN4xx name-format).
/// Distinct from <see cref="ConformanceChecker"/>: that proves a file is syntactically well-formed, this flags
/// facts that don't make chronological or biological sense. Each rule lives in its own
/// <see cref="IPlausibilityRule"/> under <c>Validate/Plausibility</c>.
///
/// Every rule is a <see cref="GedDiagnosticSeverity.Warning"/> except GEN302 (ancestor cycle) and GEN401 (invalid
/// name characters, a house policy), which are errors, and GEN405/GEN406, which are info: a chronological or age
/// outlier sometimes is correct and this checker cannot see the source behind the fact, but a person being their
/// own ancestor is logically impossible.
/// </summary>
public static class PlausibilityChecker
{
    // Registration order is the order findings of equal severity and code are reported in.
    static readonly IReadOnlyList<IPlausibilityRule> Rules =
    [
        new CanonicalEventOrderRule(),
        new ParentAgeAtBirthRule(),
        new MarriageAgeRule(),
        new SpousalAgeGapRule(),
        new ChildrenSpanRule(),
        new ChildrenMarriageMismatchRule(),
        new AgeAtDeathRule(),
        new DiedTooYoungRule(),
        new PossibleDuplicateRule(),
        new AncestorCycleRule(),
        new TooManyChildrenRule(),
        new MultipleParentFamiliesRule(),
        new ManySpousesRule(),
        new DisconnectedIndividualRule(),
        new NameCharactersRule(),
        new PlaceholderGivenNameRule(),
        new MissingSexRule(),
        new SameSexMarriageRule(),
        new SpousesShareSurnameRule(),
    ];

    /// <summary>
    /// Run every rule against <paramref name="doc"/>, sorted by severity then code.
    /// <paramref name="duplicateCheckScope"/> restricts GEN301 (possible duplicate) to the given people as the query
    /// side of the match, still scored against their full same-surname bucket; null sweeps the whole document.
    /// <paramref name="cancellationToken"/> is checked between rules and inside GEN301's loop, the one rule whose
    /// single call can be large enough for a between-rules check to be too coarse.
    /// </summary>
    public static IReadOnlyList<GedDiagnostic> Check(
        GedDocument doc, IReadOnlySet<string>? duplicateCheckScope = null, CancellationToken cancellationToken = default)
    {
        var context = new PlausibilityContext(doc, duplicateCheckScope, cancellationToken);
        var diagnostics = new List<GedDiagnostic>();

        foreach (var rule in Rules)
        {
            cancellationToken.ThrowIfCancellationRequested();
            rule.Check(context, diagnostics);
        }

        return [.. diagnostics.OrderBy(d => d.Severity).ThenBy(d => d.Code, StringComparer.Ordinal)];
    }
}
