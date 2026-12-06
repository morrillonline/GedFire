using GedCore.Apply;

namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN511: a birth cited at QUAY 2 or 3 to a record made more than a year after it. A record of a later event states a
/// birth as secondary information, so it supports it at QUAY 1 at most. The year's margin admits a birth register.
/// </summary>
internal sealed class LaterRecordBirthRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var (item, record, birth, citations) in Births(context))
        {
            if (EvidenceValues.LatestYear(birth) is not { } born) continue;
            foreach (var citation in EvidenceValues.Evidence(citations).Where(c => c.Quay >= 2))
            {
                var later = context.SourceFindings(citation)
                    .Select(f => EvidenceValues.EarliestYear(f.Record?.EventDate) - born)
                    .OfType<int>().Where(years => years > 1).DefaultIfEmpty().Max();
                if (later > 1)
                    report.Warn("GEN511", $"{EvidenceValues.ItemLabel(item)}: {record} BIRT cites a record made {later} years after the birth at QUAY " +
                        $"{citation.Quay}; a birth stated by a later record is secondary information, at most QUAY 1.", record, "BIRT");
            }
        }
    }

    // Every BIRT the items cite: those they write, and those a citation op adds a citation to.
    static IEnumerable<(int Item, string Record, string? Birth, IReadOnlyList<Citation> Citations)> Births(EvidenceContext context)
    {
        foreach (var write in context.Journal.Facts.Where(f => f.Tag == "BIRT"))
            yield return (write.Item, write.Record, EvidenceValues.DateOf(write.Node), write.Citations);
        foreach (var item in context.Items)
            foreach (var op in item.Ops.OfType<CreateOrUpdateCitationOp>().Where(op => op.Fact == "BIRT"))
            {
                string record = context.Resolve(op.Record);
                var birth = context.Record(record)?.FirstChild("BIRT");
                yield return (item.Number, record, birth is null ? null : EvidenceValues.DateOf(birth), op.Citations);
            }
    }
}
