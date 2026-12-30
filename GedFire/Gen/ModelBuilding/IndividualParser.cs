using GedCore;
using GedCore.Apply;

namespace GedFire.Gen.ModelBuilding;

internal sealed class IndividualParser(
    PendingReferences pending, EventParser events, SourceRefParser sourceRefs, NoteParser notes, MediaLinkParser mediaLinks)
{
    // GEDCOM 7 individual events not held in a dedicated GedIndividual field, and family events
    // misplaced on a person, kept so they can be seen and withdrawn.
    static readonly HashSet<string> OtherEventTags =
    [
        "ADOP", "BAPM", "BARM", "BASM", "BLES", "BURI", "CHR", "CHRA", "CONF",
        "CREM", "EMIG", "EVEN", "FCOM", "GRAD", "IMMI", "NATU", "ORDN", "RETI",
        .. FamilyEvents.Tags,
    ];

    // GEDCOM 7 individual attributes. TITL also prefixes the name; NMR 0 is read as never married.
    internal static readonly HashSet<string> AttributeTags =
    [
        "CAST", "DSCR", "EDUC", "IDNO", "NATI", "NCHI", "NMR", "OCCU", "PROP", "RELI", "SSN", "TITL", "FACT",
    ];

    public GedIndividual Parse(GedRecord rec)
    {
        var indi = new GedIndividual { Xref = rec.Xref ?? "" };
        string? parentXref = null;
        List<string>? spouseXrefs = null;
        bool named = false;

        GedEvent Fact(GedRecord child)
        {
            var fact = events.Parse(child, child.Tag);
            indi.Facts.Add(fact);
            return fact;
        }

        // A person has one name, one birth, one death and one parent family here. GEDCOM
        // prefers the first of several, so a later one is only listed.
        foreach (var child in rec.Children)
        {
            switch (child.Tag)
            {
                case "NAME" when !named:
                    named = true;
                    ReadName(indi, child);
                    break;
                case "NAME":
                    indi.OtherNames.Add(ReadAlternateName(child));
                    break;
                case "SOUR":
                    indi.Sources.Add(sourceRefs.Parse(child));
                    break;
                case "SEX":
                    ReadSex(indi, child);
                    break;
                case "TITL":
                    indi.Title = child.Value;
                    indi.Attributes.Add(Fact(child));
                    break;
                case "RESN":
                    indi.Restriction = child.Value.Trim().ToUpperInvariant();
                    break;
                case "BIRT" when indi.Birth is null:
                    indi.Birth = Fact(child);
                    break;
                case "DEAT" when indi.Death is null:
                    indi.Death = Fact(child);
                    break;
                case "WILL":
                    indi.Will = Fact(child);
                    break;
                case "PROB":
                    indi.Probate = Fact(child);
                    break;
                case "NMR" when indi.NeverMarried is null && child.Value.Trim() == "0":
                    indi.NeverMarried = Fact(child);
                    break;
                case "CENS":
                case "RESI":
                    indi.Census.Add(Fact(child));
                    break;
                case var tag when OtherEventTags.Contains(tag):
                    indi.OtherEvents.Add(Fact(child));
                    break;
                case var tag when AttributeTags.Contains(tag):
                    indi.Attributes.Add(Fact(child));
                    break;
                case "FAMS":
                    if (child.Value.Length > 0)
                        (spouseXrefs ??= []).Add(child.Value);
                    break;
                case "FAMC":
                    if (parentXref is null && child.Value.Length > 0 && !child.IsVoidPointer) parentXref = child.Value;
                    break;
                case "OBJE":
                    mediaLinks.AddIndividualLink(child, indi);
                    break;
                case "NOTE":
                case "SNOTE":
                    notes.Parse(indi.NarrativeNotes, child);
                    break;
                case "BIRT" or "DEAT" or "NMR":
                    Fact(child);
                    break;
                default:
                    if (ExtensionFacts.IsFact(child)) Fact(child);
                    break;
            }
        }

        if (rec.ChildrenByTag("NAME").Take(2).ToList() is [var primary, _]) indi.PrimaryNameAmongSeveral = primary.FullValue();
        if (parentXref != null) pending.ParentFamilyXrefs[indi] = parentXref;
        if (spouseXrefs != null) pending.SpouseFamilyXrefs[indi] = spouseXrefs;

        return indi;
    }

    GedAlternateName ReadAlternateName(GedRecord nameRec)
    {
        var name = new GedAlternateName(nameRec.FullValue(), nameRec.FirstChild("TYPE")?.Value);
        foreach (var sub in nameRec.Children)
        {
            if (sub.Tag == "SOUR")
                name.Sources.Add(sourceRefs.Parse(sub));
            else if (sub.Tag is "NOTE" or "SNOTE")
                notes.Parse(name.Notes, sub);
        }
        return name;
    }

    // The NAME's narrative children are read in document order so a migrated inline note (a 2 NOTE)
    // keeps its position among the name's SOUR citations instead of being appended after them.
    void ReadName(GedIndividual indi, GedRecord nameRec)
    {
        SetFullname(indi, nameRec.FullValue());
        foreach (var sub in nameRec.Children)
        {
            if (sub.Tag == "SOUR")
                indi.NameSources.Add(sourceRefs.Parse(sub));
            else if (sub.Tag is "NOTE" or "SNOTE")
                notes.AddNameNote(indi, sub);
        }
    }

    static void ReadSex(GedIndividual indi, GedRecord sexRec)
    {
        indi.Sex = sexRec.Value.ToUpperInvariant() is "M" or "F" or "X" ? sexRec.Value.ToUpperInvariant() : null;
        indi.IsMale = indi.Sex == "M";
        indi.SexRecorded = indi.Sex is "M" or "F";
    }

    // GedNamePayload.Split (GedCore) owns the slash tokenizing; the no-slash fallback (whole value as last name)
    // is this builder's own longstanding policy.
    static void SetFullname(GedIndividual indi, string nameValue)
    {
        var (fm, ln) = GedNamePayload.Split(nameValue);
        if (ln is not null)
        {
            indi.LastNameRaw = ln;
            int sp = fm.IndexOf(' ');
            if (sp < 0) { indi.FirstName = fm; indi.MiddleName = ""; }
            else { indi.FirstName = fm[..sp].Trim(); indi.MiddleName = fm[(sp + 1)..].Trim(); }
            indi.Fullname = (fm.Length > 0 ? fm + " " : "") + indi.LastNameRaw;
        }
        else
        {
            indi.Fullname = nameValue;
            indi.LastNameRaw = nameValue;
        }
    }
}
