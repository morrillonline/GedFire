namespace GedCore.Validate.Evidence;

/// <summary>GEN603: a new source with a web address and no access date.</summary>
internal sealed class SourceAccessDateRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var source in context.NewSources.Where(op => !string.IsNullOrWhiteSpace(op.Url) && string.IsNullOrWhiteSpace(op.Accessed)))
            report.Warn("GEN603", $"new source {source.Xref} \"{source.Title}\" has a url and no accessed date; give the date the page was read.",
                source.Xref, "SOUR");
    }
}
