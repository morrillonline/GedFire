using GedCore.Matching;

namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN405 for a wife the changeset creates: a new wife with her husband's surname (or, with no husband, a child's) is
/// usually his name entered for a maiden name nobody knows. A Warning unless a finding drafted into her item gives that
/// maiden name, or commentary explains a same-surname marriage; then Info, as GEN405 is for a wife the tree already holds.
/// </summary>
internal sealed class NewWifeSurnameRule : IEvidenceRule
{
    public const string Code = "GEN405";

    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var wife in context.NewPeople.DistinctBy(p => p.Xref))
            foreach (var family in context.After.Records.Where(r => r.Tag == "FAM" && r.FirstChild("WIFE")?.Value == wife.Xref))
            {
                string surname = Surname(EvidenceValues.NameOf(context.Record(wife.Xref)));
                if (UnknownName.IsPlaceholder(surname) || !SharedWith(context, family).Contains(surname)) continue;

                string message = $"{family.Xref} husband and new wife {wife.Xref} both have surname \"{surname}\"; the wife's married name may have " +
                    "been entered as her maiden name -- use Unknown when the maiden name is not known, or explain a same-surname marriage in commentary.";
                if (MaidenNameStated(context, wife, surname)) report.Info(Code, message, family.Xref, "FAM");
                else report.WarnUnlessExplained(Code, Explained(context, wife, family.Xref!), message, family.Xref, "FAM");
            }
    }

    // The husband's surname, or each child's when the family has no husband.
    static HashSet<string> SharedWith(EvidenceContext context, GedRecord family)
    {
        var others = family.FirstChild("HUSB") is { } husband ? [husband.Value] : family.ChildrenByTag("CHIL").Select(c => c.Value).ToList();
        return [.. others.Select(x => Surname(EvidenceValues.NameOf(context.Record(x))))];
    }

    // A record person of a finding drafted into her item gives her surname as a maiden name.
    static bool MaidenNameStated(EvidenceContext context, CreatedPerson wife, string surname) =>
        context.Table.ItemOf.Where(e => e.Value == wife.Item)
            .Select(e => context.SuppliedFinding(e.Key)).OfType<EvidenceFinding>()
            .SelectMany(f => f.Record?.Persons ?? [])
            .Any(p => p.MaidenName is not null && PersonNameNormalizer.Normalize(p.MaidenName) == surname);

    static bool Explained(EvidenceContext context, CreatedPerson wife, string family) =>
        EvidenceContext.HasCommentary(context.Journal.Links.Where(l => l.Item == wife.Item && l.Family == family && l.Person == wife.Xref)
            .SelectMany(l => l.Citations)
            .Concat(context.Journal.Facts.Where(f => f.Item == wife.Item && f.Record == wife.Xref).SelectMany(f => f.Citations)));

    static string Surname(string name) => PersonNameNormalizer.Normalize(GedNamePayload.Split(name).Surname);
}
