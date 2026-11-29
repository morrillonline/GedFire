using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// Writes the prose a person's or family's notes and name sources carry, inside the card of the person it
/// describes, so a page full of people never shows a shared blob whose subject is ambiguous.
/// </summary>
internal sealed class NoteWriter(SourceWriter sources)
{
    // A "note" source (the personal-note prose, or a NOTE-derived source) becomes a paragraph;
    // a real source reference becomes a footnoted line.
    public void WritePersonNotes(GedIndividual indi, WebPage page)
    {
        WriteNarrativeNotes(indi.NarrativeNotes, page);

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
            foreach (var sref in refs) sources.Write(sref, page, allowInline: false);
            page.Write("</p>\r\n");
        }
    }

    // Every paragraph is a p.bio-inline, plain or HTML alike: an uncited note opens with "NOTE: ",
    // and a cited note's footnotes close its last paragraph.
    public void WriteNarrativeNotes(IEnumerable<GedNarrativeNote> notes, WebPage page)
    {
        foreach (var note in notes)
        {
            bool isHtml = string.Equals(note.Mime, "text/html", StringComparison.OrdinalIgnoreCase);
            var paragraphs = isHtml ? NarrativeHtml.Paragraphs(note.Text) : [LineBreaks(Escape(note.Text))];
            if (paragraphs.Count == 0) paragraphs = [""];
            for (int i = 0; i < paragraphs.Count; i++)
            {
                page.Write("<p class=\"bio-inline\">");
                if (i == 0 && note.Sources.Count == 0) page.Write("NOTE: ");
                page.Write(paragraphs[i]);
                if (i == paragraphs.Count - 1)
                    foreach (var source in note.Sources)
                        sources.Write(source, page, allowInline: false);
                page.Write("</p>\r\n");
            }
        }
    }
}
