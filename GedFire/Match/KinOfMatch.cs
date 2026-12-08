using GedFire.Gen;

namespace GedFire.Match;

/// <summary>
/// How tree people are related to one chosen tree person, read from the shortest chain of parent and child links
/// between them: up to a parent or grandparent, then down. A person whose shortest chain has another shape, or is
/// longer than a first cousin's, has no relationship here.
/// </summary>
public sealed class KinOfMatch
{
    static readonly (int Up, int Down, string Name)[] Kinds =
    [
        (1, 0, "parent"), (0, 1, "child"), (1, 1, "sibling"), (2, 0, "grandparent"), (0, 2, "grandchild"),
        (2, 1, "uncle or aunt"), (1, 2, "nephew or niece"), (2, 2, "first cousin"),
    ];

    const int Reach = 4;

    readonly Dictionary<GedIndividual, string> _kinds = [];

    public KinOfMatch(GedIndividual chosen)
    {
        var distances = Distances(chosen);
        foreach (var (up, down, name) in Kinds)
            foreach (var person in Down(Up([chosen], up), down))
                if (distances.TryGetValue(person, out int distance) && distance == up + down)
                    _kinds.TryAdd(person, name);
    }

    /// <summary>The relationship of <paramref name="person"/> to the chosen person, e.g. "nephew or niece"; null when none.</summary>
    public string? Of(GedIndividual person) => _kinds.GetValueOrDefault(person);

    static IEnumerable<GedIndividual> Up(IEnumerable<GedIndividual> people, int generations) =>
        generations == 0 ? people : Up(people.SelectMany(TreeKin.Parents).Distinct(), generations - 1);

    static IEnumerable<GedIndividual> Down(IEnumerable<GedIndividual> people, int generations) =>
        generations == 0 ? people : Down(people.SelectMany(TreeKin.Children).Distinct(), generations - 1);

    // The fewest parent or child links from the chosen person to each person within reach.
    static Dictionary<GedIndividual, int> Distances(GedIndividual chosen)
    {
        var distances = new Dictionary<GedIndividual, int> { [chosen] = 0 };
        var frontier = new List<GedIndividual> { chosen };
        for (int distance = 1; distance <= Reach && frontier.Count > 0; distance++)
        {
            var next = new List<GedIndividual>();
            foreach (var person in frontier.SelectMany(p => TreeKin.Parents(p).Concat(TreeKin.Children(p))))
                if (distances.TryAdd(person, distance)) next.Add(person);
            frontier = next;
        }
        return distances;
    }
}
