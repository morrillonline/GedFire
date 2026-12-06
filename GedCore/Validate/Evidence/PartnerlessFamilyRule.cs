namespace GedCore.Validate.Evidence;

/// <summary>GEN604: a family the changeset creates that holds neither a husband nor a wife.</summary>
internal sealed class PartnerlessFamilyRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var (placeholder, xref) in context.Journal.Minted)
            if (context.Record(xref) is { Tag: "FAM" } family && family.FirstChild("HUSB") is null && family.FirstChild("WIFE") is null)
                report.Warn("GEN604", $"new family {xref} ({placeholder}) has no husband or wife; name the parent the record states, " +
                    "or add the child to the family that holds them.", xref, "FAM");
    }
}
