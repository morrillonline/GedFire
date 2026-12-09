using System.Text.RegularExpressions;
using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// Writes the prose that notes and name sources carry. Callers place it under the name of the person or
/// couple it describes, so a page full of people never shows prose whose subject is ambiguous.
/// </summary>
internal sealed partial class NoteWriter(SourceWriter sources)
{
    public void WritePersonNotes(GedIndividual indi, WebPage page)
    {
        WriteNarrativeNotes(indi.NarrativeNotes, page);
        WriteNameSources(indi, page);
    }

    // A "note" source (the personal-note prose, or a NOTE-derived source) becomes a paragraph;
    // a real source reference becomes a footnoted line.
    public void WriteNameSources(GedIndividual indi, WebPage page)
    {
        foreach (var sref in indi.NameSources)
            if (sref.IsNote && sref.DataText.Trim().Length > 0)
            {
                page.Write("<p class=\"bio-inline\">");
                sources.Write(sref, page, allowInline: true);
                page.Write("</p>\r\n");
            }

        var refs = indi.NameSources.Where(s => !s.IsNote).ToList();
        if (refs.Count > 0)
        {
            page.Write("<p class=\"bio-inline note-src\">Name source:");
            sources.WriteAll(refs, page);
            page.Write("</p>\r\n");
        }
    }

    /// <summary>Notes as the muted paragraphs of a card.</summary>
    public void WriteNarrativeNotes(IEnumerable<GedNarrativeNote> notes, WebPage page) =>
        WriteNotes(notes, page, "<p class=\"bio-inline\">");

    /// <summary>Notes as the plain paragraphs of a biography section, which the theme styles.</summary>
    public void WriteBiography(IEnumerable<GedNarrativeNote> notes, WebPage page) =>
        WriteNotes(notes, page, "<p>");

    void WriteNotes(IEnumerable<GedNarrativeNote> notes, WebPage page, string paragraphTag)
    {
        foreach (var note in notes)
            WriteNote(note, page, paragraphTag);
    }

    // An uncited note opens with "NOTE: ", and a cited note's footnotes close its last paragraph.
    void WriteNote(GedNarrativeNote note, WebPage page, string paragraphTag)
    {
        var paragraphs = Paragraphs(note);
        for (int i = 0; i < paragraphs.Count; i++)
        {
            page.Write(paragraphTag);
            if (i == 0 && note.Sources.Count == 0) page.Write("NOTE: ");
            page.Write(paragraphs[i]);
            if (i == paragraphs.Count - 1) sources.WriteAll(note.Sources, page);
            page.Write("</p>\r\n");
        }
    }

    // A note with nothing to print still gets its paragraph, which carries its footnotes.
    static List<string> Paragraphs(GedNarrativeNote note)
    {
        bool isHtml = string.Equals(note.Mime, "text/html", StringComparison.OrdinalIgnoreCase);
        var paragraphs = isHtml ? NarrativeHtml.Paragraphs(note.Text) : PlainParagraphs(note.Text);
        return paragraphs.Count > 0 ? paragraphs : [""];
    }

    static List<string> PlainParagraphs(string text) =>
        [.. BlankLines().Split(text.Replace("\r\n", "\n"))
            .Where(part => part.Trim().Length > 0)
            .Select(part => LineBreaks(Escape(part)))];

    // A run of blank lines parts two paragraphs; a single line break stays inside its paragraph.
    [GeneratedRegex(@"\n(?:[ \t]*\n)+")]
    private static partial Regex BlankLines();
}
