namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN542: a finding in the changeset claims a date or place that contradicts the one a single-valued fact is written
/// with. The finding must be cited on the fact, never dropped; once it is, the choice is explained in commentary.
/// </summary>
internal sealed class UncitedConflictRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var write in context.Journal.Facts.GroupBy(f => (f.Record, f.Tag)).Select(g => g.Last()))
        {
            if (context.Record(write.Record) is not { } record || !EvidenceValues.IsSingleValued(record, write.Tag)) continue;
            string? date = EvidenceValues.DateOf(write.Node), place = EvidenceValues.PlaceOf(write.Node);
            var conflicts = context.Table.Claims
                .Where(c => c.Record is not null && context.Resolve(c.Record) == write.Record && string.Equals(c.Fact, write.Tag, StringComparison.OrdinalIgnoreCase))
                .Where(c => EvidenceValues.DatesContradict(c.Date, date) || EvidenceValues.PlacesContradict(c.Place, place))
                .DistinctBy(c => c.Finding);
            if (!conflicts.Any()) continue;

            var citations = context.FactCitations(write.Record, write.Tag);
            string written = string.Join(" at ", new[] { date, place }.OfType<string>());
            foreach (var claim in conflicts)
            {
                string claimed = string.Join(" at ", new[] { claim.Date, claim.Place }.OfType<string>());
                string message = $"{EvidenceValues.ItemLabel(write.Item)}: {write.Record} {write.Tag} {written} is contradicted by finding {claim.Finding} ({claimed})";
                if (!citations.Any(c => c.Findings.Contains(claim.Finding)))
                    report.Warn("GEN542", $"{message}, which the fact does not cite; cite it on the fact, never drop it, and explain the choice in commentary.",
                        write.Record, write.Tag);
                else
                    report.WarnUnlessExplained("GEN542", EvidenceContext.HasCommentary(citations),
                        $"{message}, cited on the fact; explain the choice in commentary.", write.Record, write.Tag);
            }
        }
    }
}
