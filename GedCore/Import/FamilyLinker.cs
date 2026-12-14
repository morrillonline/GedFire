using GedCore.Apply;

namespace GedCore.Import;

/// <summary>
/// Links master people into the families an import matched or created: a child the master family lacks gets its
/// <c>CHIL</c>, and a matched person gets the <c>FAMS</c> or <c>FAMC</c> back-link, carrying the source link's details
/// (such as <c>PEDI</c>). A new person's own record already holds its links.
/// </summary>
internal sealed class FamilyLinker(MergeContext context, ImportResolver resolver, FamilyPlan plan)
{
    static readonly string[] BeforeFams = ["FAMC", "UID", "CHAN"];
    static readonly string[] BeforeFamc = ["UID", "CHAN"];

    public void LinkMatched(GedRecord family, GedRecord source)
    {
        foreach (string child in FamilyPlan.Children(source))
        {
            if (resolver.Find(child) is not { } member) continue;
            if (!family.ChildrenByTag("CHIL").Any(c => c.Value == member))
            {
                int at = family.Children.FindLastIndex(c => c.Tag is "CHIL" or "HUSB" or "WIFE") + 1;
                NodeBuilder.Attach(family, NodeBuilder.NewNode(1, "CHIL", member), at);
                context.Mutated();
                context.Report.RelationshipsAdded++;
            }
            if (plan.DecisionFor(child).Outcome == PersonOutcome.Matched) Link(member, child, "FAMC", family.Xref!);
        }
    }

    public void LinkNew(string family, GedRecord source)
    {
        var links = FamilyPlan.Partners(source).Select(p => (Person: p, Tag: "FAMS"))
            .Concat(FamilyPlan.Children(source).Select(c => (Person: c, Tag: "FAMC")));
        foreach (var (person, tag) in links)
            if (plan.DecisionFor(person).Outcome == PersonOutcome.Matched && plan.Writes(person)
                && Link(plan.DecisionFor(person).MasterXref!, person, tag, family))
                context.Report.RelationshipsAdded++;
    }

    bool Link(string master, string source, string tag, string family)
    {
        var person = context.MasterRecord(master)!;
        if (person.ChildrenByTag(tag).Any(c => c.Value == family)) return false;

        var held = context.SourceRecord(source)?.ChildrenByTag(tag).FirstOrDefault(c => resolver.Find(c.Value) == family);
        var link = (held is null ? null : resolver.Copy(held, 1)) ?? NodeBuilder.NewNode(1, tag, family);
        var before = tag == "FAMS" ? BeforeFams : BeforeFamc;
        int at = person.Children.FindIndex(c => before.Contains(c.Tag));
        NodeBuilder.Attach(person, link, at < 0 ? null : at);
        context.Mutated();
        return true;
    }
}
