namespace GedCore.Drafting;

/// <summary>
/// One text of a finding's record that a draft quotes (a claim's excerpt, or else the whole extract), with the grade it is
/// cited at and where the draft grades it. <see cref="Drafted"/> is false for a cited finding's own claim, which only
/// states the grade its text carries.
/// </summary>
internal sealed record GradedText(string Finding, string Text, int Quay, string Path, bool Drafted);

/// <summary>Every text a draft grades: each finding's own facts and relations, and each cite of a fact, relation or note.</summary>
internal static class GradedTexts
{
    public static IEnumerable<GradedText> Of(IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote> notes, CitableFindings citable)
    {
        foreach (var cited in citable.CitedOnly)
            foreach (var (text, quay, path) in OwnClaims(cited, $"finding \"{cited.Id}\""))
                yield return new GradedText(cited.Id, text, quay, path, false);
        for (int f = 0; f < findings.Count; f++)
            foreach (var (text, quay, path) in OwnClaims(findings[f], $"findings[{f}]"))
                yield return new GradedText(findings[f].Id, text, quay, path, true);
        foreach (var (owner, cite, path, _) in DraftChecks.Cites(findings, notes))
            if (citable.Cited(owner, cite) is { } cited)
                yield return new GradedText(cited.Id, cite.Excerpt ?? cited.Extract, cite.Quay, path, true);
    }

    static IEnumerable<(string Text, int Quay, string Path)> OwnClaims(DraftFinding finding, string path)
    {
        for (int i = 0; i < finding.Facts.Count; i++)
            if (finding.Facts[i].CitesFinding)
                yield return (finding.Facts[i].Excerpt ?? finding.Extract, finding.Facts[i].Quay, $"{path}.facts[{i}]");
        for (int r = 0; r < finding.Relations.Count; r++)
            if (finding.Relations[r].CitesFinding)
                yield return (finding.Relations[r].Excerpt ?? finding.Extract, finding.Relations[r].Quay, $"{path}.relations[{r}]");
    }
}
