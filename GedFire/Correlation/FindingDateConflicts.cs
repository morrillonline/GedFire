using GedCore.Correlation;

namespace GedFire.Correlation;

/// <summary>
/// Findings that give one record different dates for one vital fact: each is told of the other, so the agent keeps the
/// better-supported value and cites the other finding on it.
/// </summary>
public static class FindingDateConflicts
{
    static readonly HashSet<string> VitalTags = ["BIRT", "CHR", "BAPM", "DEAT", "BURI", "MARR"];

    /// <param name="findings">Every finding to compare, drafted and context alike.</param>
    /// <returns>The to-do messages for each finding, by id.</returns>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Find(IEnumerable<CorrelationFinding> findings)
    {
        var stated = findings
            .SelectMany(f => f.Draft.Facts
                .Where(fact => fact.Date is not null && fact.Withdraw is null && !fact.CommentaryOnly && VitalTags.Contains(fact.Tag))
                .Select(fact => (f.Id, fact)))
            .GroupBy(s => (s.fact.Record, s.fact.Tag));

        var todos = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var group in stated)
            foreach (var mine in group)
                foreach (var other in group.Where(o => o.Id != mine.Id && FindingDates.Conflict(mine.fact.Date, o.fact.Date)))
                {
                    string message = $"this finding's {mine.fact.Tag} date \"{mine.fact.Date}\" on {mine.fact.Record} differs from \"{other.fact.Date}\" in {other.Id}: " +
                                     "keep the better-supported value, cite the other finding on the fact (cites), and say why in the commentary.";
                    var list = todos.TryGetValue(mine.Id, out var held) ? held : todos[mine.Id] = [];
                    if (!list.Contains(message)) list.Add(message);
                }
        return todos.ToDictionary(t => t.Key, t => (IReadOnlyList<string>)t.Value, StringComparer.Ordinal);
    }
}
