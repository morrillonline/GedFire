using GedCore.Apply;

namespace GedCore.Drafting;

/// <summary>
/// Places a fact of a repeatable tag (CENS, RESI, OCCU…) among the instances a record already holds, by its date:
/// a date no instance has is added, a date one instance has updates that instance, and a date several have is refused.
/// A dated value that only an undated instance holds dates that instance.
/// Placing by date keeps a drafted op landing where it was meant to after another changeset adds instances of the tag.
/// </summary>
internal static class RepeatableFacts
{
    public static bool IsRepeatable(string tag) => !CreateOrUpdateVitalOp.IsSingleValued(tag);

    /// <summary>
    /// The one held instance a fact with this date updates, or null when the fact is added. A fact with no date, or with
    /// substructures (the held ones are not known), is always added. A fact with a value, such as an occupation, updates
    /// only an instance with that value, so "husbandman, 1783" is added beside "yeoman, 1783".
    /// </summary>
    public static ExistingFact? InstanceOnDate(IReadOnlyList<ExistingFact> held, string? date, string? value, bool hasSubstructures)
    {
        if (date is null || hasSubstructures) return null;
        var onDate = OnDate(WithValue(held, value), date);
        return onDate.Count == 1 ? onDate[0] : null;
    }

    /// <summary>
    /// The undated held instance a dated fact with this value dates, or null when there is none to date. The op selects it
    /// by value alone, so no other instance may hold that value, and a place it holds must agree with the fact's.
    /// </summary>
    public static ExistingFact? UndatedInstanceWithValue(IReadOnlyList<ExistingFact> held, ItemDrafting.FactKey fact)
    {
        if (fact.Date is null || fact.Value is null || fact.Substructures.Length > 0) return null;
        return WithValue(held, fact.Value) is [{ Date: null } only] && PlacesAgree(only.Place, fact.Place) ? only : null;
    }

    static bool PlacesAgree(string? held, string? given) =>
        held is null || given is null || Specificity.PlaceSupersedes(held, given) || Specificity.PlaceSupersedes(given, held);

    /// <summary>The refusal for each fact whose date several held instances have, so the draft cannot tell which it means.</summary>
    public static IEnumerable<string> Errors(IReadOnlyList<DraftFinding> findings, IRecordHistory? history)
    {
        if (history is null) yield break;
        for (int f = 0; f < findings.Count; f++)
            for (int i = 0; i < findings[f].Facts.Count; i++)
            {
                var fact = findings[f].Facts[i];
                if (!IsPlacedByDate(fact)) continue;
                var onDate = OnDate(WithValue(history.FactsOn(fact.Record, fact.Tag), fact.Value), fact.Date!);
                if (onDate.Count > 1) yield return AmbiguousDate($"findings[{f}].facts[{i}]", fact, onDate);
            }
    }

    static bool IsPlacedByDate(DraftFact fact) =>
        fact.CitesFinding && !fact.CiteOnly && IsRepeatable(fact.Tag) && fact.Date is not null && fact.Substructures.Count == 0;

    static IReadOnlyList<ExistingFact> WithValue(IReadOnlyList<ExistingFact> held, string? value) =>
        value is null ? held : [.. held.Where(e => string.Equals(e.Value?.Trim(), value.Trim(), StringComparison.OrdinalIgnoreCase))];

    // A bare year names every plain date in that year.
    static List<ExistingFact> OnDate(IReadOnlyList<ExistingFact> held, string date) =>
        [.. held.Where(e => e.Date is not null && (Specificity.SameDate(e.Date, date) || Specificity.InYear(e.Date, date)))];

    static string AmbiguousDate(string path, DraftFact fact, IReadOnlyList<ExistingFact> onDate) =>
        $"{path} {fact.Tag} on {fact.Record} dated {fact.Date} matches {onDate.Count} existing {fact.Tag} facts " +
        $"({string.Join("; ", onDate.Select(Describe))}); give the full date of one, or merge the duplicates in the tree first.";

    static string Describe(ExistingFact fact) => fact.Place is null ? fact.Date! : $"{fact.Date} at {fact.Place}";
}
