using GedCore.Apply;
using GedCore.Matching;

namespace GedCore.Validate.Plausibility;

/// <summary>
/// GEN301: a probable duplicate person. Scoring is <see cref="PossibleDuplicateFinder"/>'s, shared with
/// select_targets. A scope restricts which people are the query side: a pair with no member in scope cannot
/// be new to a changeset's before/after diff, and a whole-document sweep of a large surname group takes minutes.
/// </summary>
internal sealed class PossibleDuplicateRule : IPlausibilityRule
{
    public void Check(PlausibilityContext context, ICollection<GedDiagnostic> diagnostics)
    {
        var pairs = PossibleDuplicateFinder.Find(
            PersonRecordIndex.Build(context.Document), context.DuplicateCheckScope, context.CancellationToken);
        foreach (var pair in pairs)
            diagnostics.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, "GEN301",
                $"{pair.FirstId} and {pair.SecondId} score as a probable identity match ({pair.Score:0.0})",
                pair.FirstId, "INDI"));
    }
}
