namespace GedCore.Packages;

/// <summary>
/// The rules that span a package's items, which no single changeset can be checked for on its own: one QUAY per source,
/// page and extract, and one name per new person, which refuse the package; and one value per fact, which only warns.
/// </summary>
public static class PackageChecks
{
    public static IReadOnlyList<string> Check(IReadOnlyList<PackageChangeset> changesets, ISourceRecords sources, PackageOptions options)
    {
        var package = PackageContents.Read(changesets, sources);
        return
        [
            .. OneGradePerExtractRule.Check(package),
            .. OneNamePerPersonRule.Check(package, options.SameNamePeople),
        ];
    }

    /// <summary>What the reviewer should see across the package's items without the package being refused.</summary>
    public static IReadOnlyList<string> Warnings(IReadOnlyList<PackageChangeset> changesets, ISourceRecords sources) =>
        [.. ConflictingValuesRule.Check(PackageContents.Read(changesets, sources))];
}
