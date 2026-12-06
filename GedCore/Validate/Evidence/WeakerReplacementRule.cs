namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN551: a write that removed citations graded higher than any of its own. Weighing the informant can make that right,
/// but the reviewer should never be the first to notice it.
/// </summary>
internal sealed class WeakerReplacementRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var write in context.Journal.Facts.Where(f => f.Removed.Count > 0))
        {
            if (EvidenceValues.HighestQuay(write.Removed.Select(r => r.Quay)) is not { } old) continue;
            int written = EvidenceValues.HighestQuay(EvidenceValues.Evidence(write.Citations).Select(c => c.Quay)) ?? -1;
            if (old > written)
                report.Warn("GEN551", $"{EvidenceValues.ItemLabel(write.Item)}: {write.Record} {write.Tag}: a QUAY " +
                    $"{(written < 0 ? "ungraded" : written.ToString())} record replaces a value cited at QUAY {old}.", write.Record, write.Tag);
        }
    }
}
