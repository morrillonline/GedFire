using System.Text.RegularExpressions;
using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// Writes the prose that notes and name sources carry. Callers place it under the name of the person or
/// couple it describes, so a page full of people never shows prose whose subject is ambiguous. Each note's
/// footnotes close that note, so a reader sees which prose each source supports.
/// </summary>
internal sealed partial class NoteWriter(SourceWriter sources)
{
    const string CardParagraph = "<p class=\"bio-inline\">";
    // The theme styles the paragraphs of a biography section.
    const string BiographyParagraph = "<p>";

    /// <summary>A person's notes and the notes on their name, as the muted paragraphs of a card.</summary>
    public void WritePersonNotes(GedIndividual indi, WebPage page)
    {
        WriteNarrativeNotes(indi.NarrativeNotes, page);
        foreach (var nameNote in indi.NameNotes())
        {
            page.Write(CardParagraph + LineBreaks(Escape(nameNote.Text)) + " ");
            WriteFootnotes(nameNote, page);
            page.Write("</p>\r\n");
        }
    }

    /// <summary>Notes as the muted paragraphs of a card.</summary>
    public void WriteNarrativeNotes(IEnumerable<GedNarrativeNote> notes, WebPage page) =>
        WriteNotes(notes, page, CardParagraph);

    /// <summary>Notes as the paragraphs of a biography section.</summary>
    public void WriteBiography(IEnumerable<GedNarrativeNote> notes, WebPage page) =>
        WriteNotes(notes, page, BiographyParagraph);

    public static bool HasBiography(GedIndividual indi) => indi.NarrativeNotes.Count > 0 || indi.NameNotes().Count > 0;

    /// <summary>A person's notes, then the notes on their name, as the paragraphs of a biography section.</summary>
    public void WriteBiography(GedIndividual indi, WebPage page)
    {
        WriteBiography(indi.NarrativeNotes, page);
        foreach (var nameNote in indi.NameNotes())
            WriteParagraphs(PlainParagraphs(nameNote.Text), BiographyParagraph, page, () => WriteFootnotes(nameNote, page));
    }

    // The note's own text is its prose, so its footnotes leave it out.
    void WriteFootnotes(GedNameNote nameNote, WebPage page)
    {
        foreach (var sref in nameNote.Sources)
            sources.WriteProseFootnote(sref, page);
    }

    void WriteNotes(IEnumerable<GedNarrativeNote> notes, WebPage page, string paragraphTag)
    {
        foreach (var note in notes)
        {
            var paragraphs = Paragraphs(note);
            if (note.Sources.Count == 0) paragraphs[0] = "NOTE: " + paragraphs[0];
            WriteParagraphs(paragraphs, paragraphTag, page, () => sources.WriteAll(note.Sources, page));
        }
    }

    static void WriteParagraphs(List<string> paragraphs, string paragraphTag, WebPage page, Action writeFootnotes)
    {
        for (int i = 0; i < paragraphs.Count; i++)
        {
            page.Write(paragraphTag + paragraphs[i]);
            if (i == paragraphs.Count - 1) writeFootnotes();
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
