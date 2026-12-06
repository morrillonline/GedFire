namespace GedCore.Validate.Evidence;

/// <summary>GEN605: an item whose ops change nothing in the document as it stands, such as a repeat of an approved item.</summary>
internal sealed class UnchangedItemRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (int item in context.Journal.UnchangedItems)
            report.Warn("GEN605", $"{EvidenceValues.ItemLabel(item)} changes nothing in the document; it may repeat an item already applied. " +
                "Drop it, or check its after changesets.", null, "ITEM");
    }
}
