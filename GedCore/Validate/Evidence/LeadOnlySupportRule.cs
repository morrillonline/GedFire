using GedCore.Apply;

namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN521: a value or link no citation supports at QUAY 1 or better. A user-contributed assertion (QUAY 0) is a lead,
/// never a fact, and a citation without a grade supports nothing.
/// </summary>
internal sealed class LeadOnlySupportRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var write in context.Journal.Facts.Where(f => f.SetsValue && !Supported(f.Citations)))
            report.Warn("GEN521", $"{EvidenceValues.ItemLabel(write.Item)}: {write.Record} {write.Tag} rests only on QUAY 0 or ungraded citations; " +
                "a user-contributed assertion is a lead, never a fact. Cite a record graded QUAY 1 or better.", write.Record, write.Tag);

        foreach (var link in context.Journal.Links.GroupBy(l => (l.Op, l.Family)).Select(g => g.First()).Where(l => !Supported(l.Citations)))
            report.Warn("GEN521", $"{EvidenceValues.ItemLabel(link.Item)}: the {link.Op.Kind} link on {link.Family} rests only on QUAY 0 or " +
                "ungraded citations; a user-contributed assertion is a lead, never a relationship. Cite a record graded QUAY 1 or better.",
                link.Family, link.Tag);
    }

    static bool Supported(IEnumerable<Citation> citations) => EvidenceValues.Evidence(citations).Any(c => c.Quay >= 1);
}
