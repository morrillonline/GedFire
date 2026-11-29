namespace GedFire.Gen;

/// <summary>Builds the bibliographic text of a citation. Every citation shows its full reference: no ibid., no short form.</summary>
internal static class SourceCitationText
{
    public static string Reference(GedSourceRef sref) =>
        sref.Note.Length > 0 ? FromPreformattedNote(sref) : FromFields(sref);

    // The source's NOTE is a pre-formatted citation from FTM, cleaner than rebuilding from PUBL
    // (which carries a "Name: " prefix and trailing ";" artifacts).
    static string FromPreformattedNote(GedSourceRef sref)
    {
        string note = sref.Note;
        // FTM appends ", Source Medium: X", which is not a citation field.
        int medIdx = note.IndexOf(", Source Medium:", StringComparison.OrdinalIgnoreCase);
        if (medIdx > 0) note = note[..medIdx];
        // Drop the trailing "." and the CONT "." artifact ("\n.") from GEDCOM.
        note = note.Trim().TrimEnd('.').Trim();
        // A note a changeset composes from the title alone does not name the author.
        if (sref.Author.Length > 0 && sref.Title.Length > 0
            && note.StartsWith(sref.Title, StringComparison.Ordinal)
            && !note.Contains(sref.Author, StringComparison.OrdinalIgnoreCase))
            note = sref.Author + ", " + note;

        string page = BarePage(sref.Page);
        return page.Length > 0 ? note + ", " + page + "." : note + ".";
    }

    static string FromFields(GedSourceRef sref)
    {
        string citation = "";
        if (sref.Author.Length > 0)      citation += sref.Author + ", ";
        if (sref.Title.Length > 0)       citation += sref.Title + " ";
        if (sref.Publication.Length > 0) citation += "(" + sref.Publication + ")";

        string page = BarePage(sref.Page);
        if (page.Length > 0) citation += ", " + page;

        citation = citation.Trim();
        if (citation.Length > 0 && !citation.EndsWith('.'))
            citation += ".";
        return citation;
    }

    static string BarePage(string page)
    {
        if (page.StartsWith("page ", StringComparison.OrdinalIgnoreCase)) page = page[5..];
        if (page.StartsWith("p. ", StringComparison.OrdinalIgnoreCase)) page = page[3..];
        return page;
    }
}
