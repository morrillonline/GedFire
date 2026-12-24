using System.Text;

namespace GedFire.Gen;

/// <summary>
/// One citation of a source in escaped HTML: the source's description, the location in it, what follows the location,
/// and what it reads as when its note already describes the source.
/// </summary>
/// <param name="ItemLocator">The locator naming the item read, used when the note describes the source in full.</param>
/// <param name="IsFull">Whether this citation's description is the full reference rather than the short form.</param>
public sealed record FootnoteCitation(
    string Source, string Head, string Page, string Tail, string Locator, string ItemLocator, bool IsFull);

/// <summary>
/// A page under construction: its HTML and its notes. Each [n] marker in the body links to its entry in the Sources
/// list printed at the end, and each entry links back to its marker; the template may also preview an entry on hover.
/// Notes are numbered without gaps, and the sources cited at one point share one note, as Evidence Explained and the
/// Register write them: in the order cited, separated by semicolons. A source cited several times in one note is
/// described once, its pages joined and its other locators following.
/// </summary>
public sealed class WebPage
{
    sealed record Cited(string Text, FootnoteCitation? Citation = null);

    sealed record Note(int Position, int Number)
    {
        public List<Cited> Citations { get; } = [];

        public string Text()
        {
            var parts = Citations
                .Select((cited, index) => (cited, index))
                .GroupBy(c => c.cited.Citation?.Source ?? "\0" + c.index, c => c.cited)
                .SelectMany(same => Describe([.. same]))
                .ToList();
            return string.Join("; ", parts.Select((p, i) => i < parts.Count - 1 ? WithoutClosingPeriod(p) : p));
        }

        // The first citation describes the source; each later one adds only a page or locator not already given.
        static IEnumerable<string> Describe(IReadOnlyList<Cited> sameSource)
        {
            if (sameSource[0].Citation is not { } first)
            {
                yield return sameSource[0].Text;
                yield break;
            }

            var later = sameSource.Skip(1).Select(c => c.Citation!)
                .Select(c => first.IsFull ? c with { Locator = c.ItemLocator } : c)
                .ToList();
            var joined = IsBarePage(first.IsFull ? first with { Locator = first.ItemLocator } : first)
                ? later.Where(IsBarePage).ToList()
                : [];
            yield return joined.Count == 0
                ? sameSource[0].Text
                : first.Head + ", " + PageList.Join(joined.Select(c => c.Page).Prepend(first.Page)) + first.Tail;

            var given = new HashSet<string>(StringComparer.Ordinal) { "", first.Locator };
            foreach (var citation in later.Except(joined))
                if (given.Add(citation.Locator))
                    yield return citation.Locator;
        }

        // A location with nothing said about it, so it can join another's.
        static bool IsBarePage(FootnoteCitation citation) => citation.Locator == citation.Page + "." && PageList.Is(citation.Page);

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

    public void AddFootnote(string txt) => Add(new Cited(txt));

    public void AddFootnote(FootnoteCitation citation) =>
        Add(new Cited(citation.Page.Length > 0 ? citation.Head + ", " + citation.Page + citation.Tail : citation.Head + citation.Tail, citation));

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
