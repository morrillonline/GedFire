using GedCore.Validate.Evidence;

namespace GedCore.Packages;

/// <summary>
/// GEN543: two items of a package write contradicting dates or places on one single-valued fact of one record. Each item
/// is checked on its own, so only the package sees it. A warning naming both items; the reviewer settles which stands.
/// </summary>
internal static class ConflictingValuesRule
{
    public static IEnumerable<string> Check(PackageContents package)
    {
        foreach (var fact in package.FactValues.GroupBy(v => (v.Record, v.Fact)))
        {
            var values = fact.ToList();
            for (int i = 0; i < values.Count; i++)
                for (int j = i + 1; j < values.Count; j++)
                {
                    var (a, b) = (values[i], values[j]);
                    if (a.Where == b.Where || !EvidenceValues.DatesContradict(a.Date, b.Date) && !EvidenceValues.PlacesContradict(a.Place, b.Place))
                        continue;
                    yield return $"GEN543: {a.Where} and {b.Where} write {fact.Key.Fact} {Describe(a)} and {fact.Key.Fact} {Describe(b)} on " +
                                 $"{PackageContents.Xref(fact.Key.Record)}; keep one value, cite both records on it, and explain the choice in commentary";
                }
        }
    }

    static string Describe(PackageFactValue value) => string.Join(" at ", new[] { value.Date, value.Place }.OfType<string>());
}
