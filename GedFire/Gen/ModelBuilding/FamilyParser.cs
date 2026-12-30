using GedCore;
using GedCore.Apply;

namespace GedFire.Gen.ModelBuilding;

internal sealed class FamilyParser(
    PendingReferences pending, EventParser events, SourceRefParser sourceRefs, NoteParser notes, MediaLinkParser mediaLinks)
{
    // The family facts beyond the first MARR and DIV, which the family holds in its own fields.
    static readonly HashSet<string> FamilyFactTags =
    [
        .. FamilyEvents.Tags, "EVEN", "CENS", "RESI", "NCHI", "FACT",
    ];

    public GedFamily Parse(GedRecord rec)
    {
        var fam = new GedFamily { Xref = rec.Xref ?? "" };
        string? husbXref = null, wifeXref = null;
        List<string>? childXrefs = null;

        GedEvent Fact(GedRecord child)
        {
            var fact = events.Parse(child, child.Tag);
            fam.Facts.Add(fact);
            return fact;
        }

        foreach (var child in rec.Children)
        {
            switch (child.Tag)
            {
                case "HUSB":
                    if (child.Value != GedRecord.VoidPointer) husbXref = child.Value;
                    break;
                case "WIFE":
                    if (child.Value != GedRecord.VoidPointer) wifeXref = child.Value;
                    break;
                case "CHIL":
                    if (child.Value != GedRecord.VoidPointer)
                        (childXrefs ??= []).Add(child.Value);
                    break;
                case "MARR" when fam.Marriage is null:
                    fam.Marriage = Fact(child);
                    break;
                case "DIV" when fam.Divorce is null:
                    fam.Divorce = Fact(child);
                    break;
                case var tag when FamilyFactTags.Contains(tag):
                    fam.OtherEvents.Add(Fact(child));
                    break;
                case "SOUR":
                    fam.Sources.Add(sourceRefs.Parse(child));
                    break;
                case "NOTE":
                case "SNOTE":
                    notes.Parse(fam.NarrativeNotes, child);
                    break;
                case "OBJE":
                    mediaLinks.AddFamilyLink(child, fam);
                    break;
                default:
                    if (ExtensionFacts.IsFact(child)) Fact(child);
                    break;
            }
        }

        if (husbXref != null) pending.HusbandXrefs[fam] = husbXref;
        if (wifeXref != null) pending.WifeXrefs[fam] = wifeXref;
        if (childXrefs != null) pending.ChildXrefs[fam] = childXrefs;

        return fam;
    }
}
