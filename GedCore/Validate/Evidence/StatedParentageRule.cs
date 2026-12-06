using GedCore.Apply;
using GedCore.Matching;

namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN606: a child link no cited record supports with a stated parentage: a child-of relationship from the child, or a
/// parent-of relationship to the child. The record person is the child when bound to the child's xref, or, for a new
/// child, when the names agree. Runs only when a citation of the link names supplied findings. Cleared by commentary.
/// </summary>
internal sealed class StatedParentageRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var link in context.Journal.Links.Where(l => l.Op is CreateOrUpdateChildOp && l.Tag == "CHIL" || l.Op is CreateOrUpdateParentOp)
                     .GroupBy(l => l.Op).Select(g => g.First()))
        {
            string child = link.Op is CreateOrUpdateParentOp parent ? context.Resolve(parent.Person) : link.Person;
            var records = EvidenceValues.Evidence(link.Citations).SelectMany(context.SourceFindings)
                .Select(f => f.Record).OfType<FindingRecord>().ToList();
            if (records.Count == 0 || records.Any(r => StatesParentage(r, child, context))) continue;

            report.WarnUnlessExplained("GEN606", EvidenceContext.HasCommentary(link.Citations),
                $"{EvidenceValues.ItemLabel(link.Item)}: {link.Family} child {child}: no cited record states the child's parentage " +
                "(a child-of or parent-of relationship naming the child).", link.Family, "CHIL");
        }
    }

    static bool StatesParentage(FindingRecord record, string child, EvidenceContext context)
    {
        string childName = context.WasCreated(child) ? EvidenceValues.NameOf(context.Record(child)) : "";
        var isChild = record.Persons.Select((p, i) => (p, i))
            .Where(x => x.p.Xref == child || childName.Length > 0 && NameAgreement.SharesAGivenName(x.p.Name, childName))
            .Select(x => x.i).ToHashSet();
        return record.Relationships.Any(r => r.Type == "child-of" && isChild.Contains(r.From) || r.Type == "parent-of" && isChild.Contains(r.To));
    }
}
