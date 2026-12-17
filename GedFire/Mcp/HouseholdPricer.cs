using System.Text.Json;
using GedFire.Gen;
using GedFire.Match;
using GedFire.TargetSelection;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// research_brief's household: each relative in the brief's kin dealt exactly
// the cards select_targets in xrefs mode deals that one person, with the same
// study scope, and the points of the person and of the household summed.
// ---------------------------------------------------------------------------

/// <summary>One relative of the household, with the cards select_targets deals them alone and the cards it withholds.</summary>
public sealed record HouseholdMember(string Xref, string Name, string Relation, JsonElement Cards, JsonElement SuppressedCards);

/// <summary>The points of the person's own gaps, of every household card, and how many relatives hold a card.</summary>
public sealed record HouseholdTotals(int PersonPoints, int HouseholdPoints, int RelativesWithCards);

public static class HouseholdPricer
{
    /// <summary>Each relative of <paramref name="person"/> once, in kin's order: parents, siblings, spouses, children.</summary>
    public static IReadOnlyList<HouseholdMember> Price(
        GedIndividual person, MatchIndex index, GapRules rules, CancellationToken cancellationToken = default)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { person.Xref };
        var members = new List<HouseholdMember>();
        foreach (var (relative, relation) in Relatives(person).Where(r => seen.Add(r.Person.Xref)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var scored = NamedPeopleScorer.Score([relative], index, rules, cancellationToken);
            using var dealt = JsonDocument.Parse(WantedFileWriter.ToJsonForXrefs([], scored));
            members.Add(new HouseholdMember(
                relative.Xref, PersonDisplay.FullName(relative), relation,
                dealt.RootElement.GetProperty("targets").Clone(), dealt.RootElement.GetProperty("suppressedCards").Clone()));
        }
        return members;
    }

    public static HouseholdTotals Totals(IEnumerable<SelectionTarget> personGaps, IReadOnlyList<HouseholdMember> household) =>
        new(personGaps.Sum(g => g.Score),
            household.Sum(m => m.Cards.EnumerateArray().Sum(card => card.GetProperty("score").GetInt32())),
            household.Count(m => m.Cards.GetArrayLength() > 0));

    static IEnumerable<(GedIndividual Person, string Relation)> Relatives(GedIndividual person)
    {
        foreach (var parent in new[] { person.FamChild?.Husband, person.FamChild?.Wife }.OfType<GedIndividual>())
            yield return (parent, "parent");
        foreach (var sibling in (person.FamChild?.Children ?? []).Where(c => !ReferenceEquals(c, person)))
            yield return (sibling, "sibling");
        foreach (var spouse in person.FamSpouse.Select(f => f.SpouseOf(person)).OfType<GedIndividual>())
            yield return (spouse, "spouse");
        foreach (var child in person.FamSpouse.SelectMany(f => f.Children))
            yield return (child, "child");
    }
}
