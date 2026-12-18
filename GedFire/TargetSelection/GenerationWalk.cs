using GedFire.Gen;
using GedFire.Match;

namespace GedFire.TargetSelection;

public enum WalkDirection { Ancestors, Descendants }

/// <summary>A walk up or down the tree from one person: how many generations, and, with surnames, whose lines it follows.</summary>
public sealed record GenerationWalkRequest(WalkDirection Direction, int Count, IReadOnlyList<string> Surnames);

/// <summary>One person a walk reached, at their generation from the start (1 for parents or children), with their spouses.</summary>
public sealed record WalkedPerson(string Xref, string Name, int Generation, IReadOnlyList<string> Spouses);

/// <summary>
/// Lists a person's ancestors up to a number of generations, or their descendants down to it. Each person is listed
/// once, at the nearest generation that reaches them. With surnames the walk goes on only from people born with one of
/// them, so a line ends at a person born to another name, who is still listed.
/// </summary>
public static class GenerationWalk
{
    public static IReadOnlyList<WalkedPerson> Walk(GedIndividual start, GenerationWalkRequest request)
    {
        var surnames = new HashSet<string>(request.Surnames.Select(s => s.Trim()).Where(s => s.Length > 0), StringComparer.OrdinalIgnoreCase);
        var reached = new HashSet<string>(StringComparer.Ordinal) { start.Xref };
        var listed = new List<WalkedPerson>();
        List<GedIndividual> frontier = [start];
        for (int generation = 1; generation <= request.Count && frontier.Count > 0; generation++)
        {
            var next = new List<GedIndividual>();
            foreach (var relative in frontier.SelectMany(person => Relatives(person, request.Direction)))
            {
                if (!reached.Add(relative.Xref)) continue;
                listed.Add(new WalkedPerson(relative.Xref, PersonDisplay.FullName(relative), generation, Spouses(relative)));
                if (surnames.Count == 0 || surnames.Contains(relative.LastNameRaw)) next.Add(relative);
            }
            frontier = next;
        }
        return listed;
    }

    static IEnumerable<GedIndividual> Relatives(GedIndividual person, WalkDirection direction) =>
        direction == WalkDirection.Ancestors
            ? new[] { person.FamChild?.Husband, person.FamChild?.Wife }.OfType<GedIndividual>()
            : person.FamSpouse.SelectMany(family => family.Children);

    static IReadOnlyList<string> Spouses(GedIndividual person) =>
        [.. person.FamSpouse.Select(family => family.SpouseOf(person)).OfType<GedIndividual>().Select(spouse => spouse.Xref).Distinct(StringComparer.Ordinal)];
}
