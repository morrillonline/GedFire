namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN541: a write that replaced a value and removed the citations that supported it. A reader may meet the old value in
/// a cited record, so the choice is explained in commentary. Cleared by commentary.
/// </summary>
internal sealed class UnexplainedReplacementRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var write in context.Journal.Facts.Where(f => f.Removed.Count > 0))
            report.WarnUnlessExplained("GEN541", EvidenceContext.HasCommentary(write.Citations),
                $"{EvidenceValues.ItemLabel(write.Item)}: {write.Record} {write.Tag} replaces {write.Replaced} and removes " +
                $"{write.Removed.Count} citation(s); explain the choice in commentary.", write.Record, write.Tag);
    }
}
