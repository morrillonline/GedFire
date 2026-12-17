using GedFire.Gen;
using GedFire.Match;

namespace GedFire.TargetSelection;

/// <summary>
/// The cards of people the caller names, with no draw: every eligible gap and a man's Biography card, the cards a rule
/// withholds, and each card's GEN301 duplicates. select_targets in xrefs mode and research_brief's household both deal this way.
/// </summary>
public static class NamedPeopleScorer
{
    public static DrawResult Score(
        IReadOnlyList<GedIndividual> people, MatchIndex index, GapRules rules, CancellationToken cancellationToken = default)
    {
        var suppressedCards = new List<SuppressedCard>();
        var gaps = GapDetector.DetectForPeople(people, suppressedCards, rules);
        var targets = GapDetector.WithNamedBiographyCards(people, gaps, suppressedCards, rules);
        return DuplicateAnnotator.Annotate(
            new DrawResult { Targets = targets, Seed = null, LegendaryDiscards = [], SuppressedCards = suppressedCards },
            index, cancellationToken);
    }
}
