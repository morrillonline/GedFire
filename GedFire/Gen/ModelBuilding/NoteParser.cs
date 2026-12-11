using GedCore;

namespace GedFire.Gen.ModelBuilding;

/// <summary>Reads a record's NOTE substructures into narrative notes.</summary>
internal sealed class NoteParser(PendingReferences pending, SourceRefParser sourceRefs)
{
    public static string? Mime(GedRecord note) =>
        string.Equals(note.FirstChild("MIME")?.Value, "text/html", StringComparison.OrdinalIgnoreCase)
            ? "text/html"
            : null;

    /// <summary>
    /// An INDI- or FAM-level NOTE with SOUR citation(s) is GEDCOM 7's narrative form (produced by Ged70Upgrader
    /// from the legacy "Inline: TRUE|" citation text): the prose renders as a bio paragraph with the citation
    /// footnoted. Every note stays in the record's ordered narrative collection, cited or not.
    /// </summary>
    public void Parse(List<GedNarrativeNote> notes, GedRecord noteRec)
    {
        var citations = sourceRefs.SourceRefsOf(noteRec).ToList();
        if (citations.Count == 0)
        {
            // Pointer-ness is decided on the raw on-disk payload: an escaped text payload ("@@VOID@", "@@X@")
            // un-escapes via FullValue() into something pointer-shaped, but it is text.
            if (noteRec.IsVoidPointer) return;

            if (IsXrefPointer(noteRec.Value))
            {
                var pointer = new GedNarrativeNote();
                notes.Add(pointer);
                pending.NotePointers[pointer] = noteRec.Value;
                return;
            }
            notes.Add(Narrative(noteRec));
            return;
        }

        var narrative = Narrative(noteRec);
        narrative.Sources.AddRange(citations);
        notes.Add(narrative);
    }

    /// <summary>
    /// A NOTE substructure of NAME is positioned inline among the name's citations: its prose renders as a bio
    /// paragraph (IsNote) with the citation footnoted, or as bare prose without one. It never yields a
    /// person-level note, since a name-level note always renders with the name's source annotations.
    /// </summary>
    public void AddNameNote(GedIndividual indi, GedRecord noteRec)
    {
        var citations = sourceRefs.SourceRefsOf(noteRec).ToList();
        string prose = noteRec.FullValue();
        if (citations.Count == 0)
        {
            indi.NameSources.Add(new GedSourceRef { IsNote = true, OnNameNote = true, DataText = prose, HeldText = prose });
            return;
        }
        string held = prose;
        foreach (var sref in citations)
        {
            sref.IsNote = true;
            sref.OnNameNote = true;
            sref.DataText = prose;
            sref.HeldText = held;
            prose = "";   // prose renders once; extra citations footnote only
            indi.NameSources.Add(sref);
        }
    }

    /// <summary>Records a level-0 NOTE / SNOTE for pointers to resolve against.</summary>
    public void RegisterShared(GedRecord noteRec) =>
        pending.SharedNotes[noteRec.Xref!] = Narrative(noteRec);

    static GedNarrativeNote Narrative(GedRecord noteRec) => new()
    {
        Text = noteRec.FullValue(),
        Mime = Mime(noteRec),
    };

    static bool IsXrefPointer(string s) =>
        s.Length > 2 && s[0] == '@' && s[^1] == '@'
        && s.IndexOf('@', 1) == s.Length - 1;
}
