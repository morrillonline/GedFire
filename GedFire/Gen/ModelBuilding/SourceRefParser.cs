using GedCore;
using GedCore.Apply;

namespace GedFire.Gen.ModelBuilding;

/// <summary>Reads a record's citations (SOUR substructures) into source references, queuing each one for pass-2 resolution.</summary>
internal sealed class SourceRefParser(PendingReferences pending)
{
    /// <summary>All immediate SOUR children of a record.</summary>
    public IEnumerable<GedSourceRef> SourceRefsOf(GedRecord rec)
    {
        foreach (var child in rec.Children)
            if (child.Tag == "SOUR")
                yield return Parse(child);
    }

    /// <summary>A source reference from a "2 SOUR @Sxxx@" (or same-level) record.</summary>
    public GedSourceRef Parse(GedRecord sourRec)
    {
        var sref = new GedSourceRef();
        sref.Page = sourRec.FirstChild("PAGE")?.Value ?? "";
        if (int.TryParse(sourRec.FirstChild("QUAY")?.Value, out int quay) && quay is >= 0 and <= 3)
            sref.Quay = quay;

        ReadAnnotation(sourRec, sref);
        var linked = sourRec.ChildrenByTag("OBJE").Select(o => o.Value).ToList();
        if (linked.Count > 0) pending.CitationMedia[sref] = linked;

        // A citation's NOTE is the author's commentary on it (GEDCOM 7 NOTE_STRUCTURE).
        sref.Commentary = sourRec.FirstChild("NOTE")?.FullValue().Trim() ?? "";

        // SOUR @VOID@ cites nothing: only its commentary prints, and it is never evidence.
        if (sourRec.IsVoidPointer)
        {
            sref.CommentaryOnly = true;
            sref.NoCitation = true;
            return sref;
        }

        sref.GlobalSource = null;
        sref.SourceXref = sourRec.Value;
        pending.SourceXrefs[sref] = sourRec.Value;
        return sref;
    }

    // DATA / TEXT is the inline annotation, which may carry FTM directives.
    static void ReadAnnotation(GedRecord sourRec, GedSourceRef sref)
    {
        var text = sourRec.FirstChild("DATA")?.FirstChild("TEXT")?.FullValue() ?? "";
        if (text.Length == 0) return;

        sref.HeldText = text;
        sref.DataText = FtmCitationText.ParsePropertyList(text, out bool inline, out bool noCitation, out string shortCitation);
        if (inline) sref.IsNote = true;
        if (noCitation) sref.NoCitation = true;
        if (shortCitation.Length > 0) sref.ShortCitation = shortCitation;
    }
}
