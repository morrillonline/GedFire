namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN500 (Info): the evidence checks that read findings ran without them, because none were supplied or a citation
/// names none. GEN501: a citation names a finding the caller did not supply, so it is never guessed.
/// </summary>
internal sealed class FindingSupplyRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        var citations = EvidenceValues.Evidence(context.ItemCitations).ToList();
        if (!context.FindingsSupplied)
        {
            report.Info("GEN500", "no findings supplied; evidence checks limited. Pass the finding files the changeset was drafted from as " +
                "findingPaths to compare each write with its findings' extracts and records.", null, "SOUR");
            return;
        }

        foreach (string id in citations.SelectMany(c => c.Findings).Distinct(StringComparer.Ordinal).Where(id => !context.IsSupplied(id)))
            report.Warn("GEN501", $"finding {id} was not supplied; pass its file in findingPaths, so the citations drafted from it are checked against it.", null, "SOUR");
        if (citations.Any(c => c.Findings.Count == 0))
            report.Info("GEN500", "some citations name no findings (written by hand, or before draft_changeset wrote citation.findings); " +
                "evidence checks for them read only their page and extract.", null, "SOUR");
    }
}
