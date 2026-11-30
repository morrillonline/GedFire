namespace GedCore.Drafting;

/// <summary>
/// Refuses a page correction (<c>replacesPage</c>) that cannot be compiled: it needs the finding's locator for the
/// new page, which must differ from the held one, and one held page of a structure has one corrected page.
/// </summary>
internal static class PageCorrections
{
    public static IEnumerable<string> Errors(IReadOnlyList<DraftFinding> findings)
    {
        var corrections = new List<(string Path, string Structure, string Source, string Replaced, string? Locator)>();
        for (int f = 0; f < findings.Count; f++)
        {
            var finding = findings[f];
            string source = finding.Source.Ref ?? $"{finding.Source.Name} {finding.Source.Author}".Trim();
            for (int i = 0; i < finding.Facts.Count; i++)
                if (finding.Facts[i].ReplacesPage is { } replaced)
                {
                    var fact = finding.Facts[i];
                    corrections.Add(($"findings[{f}].facts[{i}]", string.Join(' ', new[] { $"{fact.Tag} on {fact.Record}", fact.Date?.ToUpperInvariant(), fact.Place }.OfType<string>()), source, replaced, finding.Source.Locator));
                }
            for (int r = 0; r < finding.Relations.Count; r++)
                if (finding.Relations[r].ReplacesPage is { } replaced)
                {
                    var relation = finding.Relations[r];
                    corrections.Add(($"findings[{f}].relations[{r}]", $"family {relation.Family ?? $"of {relation.Person} ({relation.Role})"}", source, replaced, finding.Source.Locator));
                }
        }

        foreach (var correction in corrections)
        {
            if (correction.Locator is null)
                yield return $"{correction.Path}.replacesPage \"{correction.Replaced}\" needs source.locator, which becomes the corrected page.";
            else if (correction.Locator == correction.Replaced)
                yield return $"{correction.Path}.replacesPage \"{correction.Replaced}\" is the finding's own locator; it names the held page to correct, so source.locator must be the corrected page.";
        }

        foreach (var clash in corrections.Where(c => c.Locator is not null)
                     .GroupBy(c => (c.Structure, c.Source, c.Replaced)).Where(g => g.Select(c => c.Locator).Distinct().Count() > 1))
            yield return $"{string.Join(" and ", clash.Select(c => c.Path))} both replace page \"{clash.Key.Replaced}\" of the {clash.Key.Structure} " +
                         $"citation with different locators ({string.Join(" and ", clash.Select(c => $"\"{c.Locator}\"").Distinct())}); a held page has one corrected page.";
    }
}
