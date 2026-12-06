namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN601: a census, residence, or policy requireDate fact written without a date. These facts repeat and are placed by
/// date, so an undated one cannot be placed.
/// </summary>
internal sealed class UndatedFactRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        var dated = new HashSet<string>(["CENS", "RESI", .. context.Options.RequireDate], StringComparer.OrdinalIgnoreCase);
        foreach (var write in context.Journal.Facts.Where(f => f.SetsValue && dated.Contains(f.Tag) && EvidenceValues.DateOf(f.Node) is null))
            report.Warn("GEN601", $"{EvidenceValues.ItemLabel(write.Item)}: {write.Record} {write.Tag} has no date, so it cannot be placed; " +
                "give the date its record states.", write.Record, write.Tag);
    }
}
