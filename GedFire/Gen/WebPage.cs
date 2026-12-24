using System.Text;

namespace GedFire.Gen;

/// <summary>
/// A page under construction: its HTML and its notes. Each [n] marker in the body links to its entry in the Sources
/// list printed at the end, and each entry links back to its marker; the template may also preview an entry on hover.
/// Notes are numbered without gaps, and the sources cited at one point share one note, as Evidence Explained and the
/// Register write them: in the order cited, separated by semicolons. A source cited several times in one note is
/// described once, followed by its other locators.
/// </summary>
public sealed class WebPage
{
    /// <param name="Source">What identifies the source cited, or null for a citation that is never combined.</param>
    /// <param name="Locator">What the citation says beyond describing its source.</param>
    sealed record Cited(string Text, string? Source, string Locator);

    sealed record Note(int Position, int Number)
    {
        public List<Cited> Citations { get; } = [];

        public string Text()
        {
            var parts = Citations
                .Select((citation, index) => (citation, index))
                .GroupBy(c => c.citation.Source ?? "\0" + c.index, c => c.citation)
                .SelectMany(Describe)
                .ToList();
            return string.Join("; ", parts.Select((p, i) => i < parts.Count - 1 ? WithoutClosingPeriod(p) : p));
        }

        // The first citation describes the source; each later one adds only a locator not already given.
        static IEnumerable<string> Describe(IEnumerable<Cited> sameSource)
        {
            var given = new HashSet<string>(StringComparer.Ordinal) { "" };
            foreach (var (citation, index) in sameSource.Select((c, i) => (c, i)))
                if (given.Add(citation.Locator) || index == 0)
                    yield return index == 0 ? citation.Text : citation.Locator;
        }

        static string WithoutClosingPeriod(string citation) => citation.EndsWith('.') ? citation[..^1] : citation;
    }

    readonly StringBuilder _html = new();
    readonly List<Note> _notes = [];
    readonly HashSet<string> _citedSources = new(StringComparer.Ordinal);
    readonly StringBuilder _afterNotes = new();
    int _position;

    /// <summary>The HTML written so far, without the list of notes.</summary>
    public string Body => _html.ToString();

    public string Url            { get; init; } = "";
    public int    FootnoteNumber => _notes.Count;

    /// <summary>Prefixes the ids of the markers and notes, so two note lists can share one HTML page.</summary>
    public string NoteIdPrefix   { get; init; } = "";

    /// <summary>The heading of the list of notes.</summary>
    public string NotesHeading   { get; init; } = "Sources";

    /// <summary>HTML placed after the list of notes, such as a second rendering of the page with notes of its own.</summary>
    public void WriteAfterNotes(string html) => _afterNotes.Append(html);

    /// <summary>True the first time the page cites <paramref name="source"/>, which then takes its full reference.</summary>
    public bool FirstCitationOf(string source) => _citedSources.Add(source);

    public void Write(string txt)
    {
        _html.Append(txt);
        _position = _html.Length;
    }

    public void AddFootnote(string txt) => Add(new Cited(txt, null, txt));

    /// <summary>A citation of <paramref name="source"/>, which reads as <paramref name="locator"/> alone when its note already describes that source.</summary>
    public void AddFootnote(string txt, string source, string locator) => Add(new Cited(txt, source, locator));

    void Add(Cited citation)
    {
        if (_notes.Count > 0 && _notes[^1].Position == _position)
        {
            _notes[^1].Citations.Add(citation);
            return;
        }

        var note = new Note(_position, _notes.Count + 1);
        note.Citations.Add(citation);
        _notes.Add(note);
        int n = note.Number;
        _html.Append("<sup><a class=\"fn\" id=\"" + NoteIdPrefix + "r" + n + "\" href=\"#" + NoteIdPrefix + "s" + n + "\">" + n + "</a></sup>");
    }

    public string FinalizeBody()
    {
        if (_notes.Count > 0)
        {
            string heading = NoteIdPrefix + "sources";
            Write("<section class=\"sources\" aria-labelledby=\"" + heading + "\">\r\n<h3 class=\"sec\" id=\"" + heading + "\">" +
                  Html.Escape(NotesHeading) + "</h3>\r\n<ol class=\"src\">\r\n");
            foreach (var note in _notes)
                Write("<li id=\"" + NoteIdPrefix + "s" + note.Number + "\" value=\"" + note.Number + "\">" + note.Text() +
                      " <a class=\"fn-back\" href=\"#" + NoteIdPrefix + "r" + note.Number + "\" aria-label=\"Back to the text\">&#8617;</a></li>\r\n");
            Write("</ol>\r\n</section>\r\n");
        }
        return _html.Append(_afterNotes).ToString();
    }
}
