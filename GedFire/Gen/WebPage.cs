using System.Text;

namespace GedFire.Gen;

/// <summary>
/// A page under construction: its HTML and its notes. Each [n] marker in the body links to its entry in the Sources
/// list printed at the end, and each entry links back to its marker; the template may also preview an entry on hover.
/// Notes are numbered without gaps, and the sources cited at one point share one note, as Evidence Explained and the
/// Register write them: in the order cited, separated by semicolons.
/// </summary>
public sealed class WebPage
{
    sealed record Note(int Position, int Number)
    {
        public List<string> Citations { get; } = [];

        public string Text() =>
            string.Join("; ", Citations.Select((c, i) => i < Citations.Count - 1 ? WithoutClosingPeriod(c) : c));

        static string WithoutClosingPeriod(string citation) => citation.EndsWith('.') ? citation[..^1] : citation;
    }

    readonly StringBuilder _html = new();
    readonly List<Note> _notes = [];
    readonly HashSet<string> _citedSources = new(StringComparer.Ordinal);
    int _position;

    public string Url            { get; init; } = "";
    public int    FootnoteNumber => _notes.Count;

    /// <summary>True the first time the page cites <paramref name="source"/>, which then takes its full reference.</summary>
    public bool FirstCitationOf(string source) => _citedSources.Add(source);

    public void Write(string txt)
    {
        _html.Append(txt);
        _position = _html.Length;
    }

    public void AddFootnote(string txt)
    {
        if (_notes.Count > 0 && _notes[^1].Position == _position)
        {
            _notes[^1].Citations.Add(txt);
            return;
        }

        var note = new Note(_position, _notes.Count + 1);
        note.Citations.Add(txt);
        _notes.Add(note);
        int n = note.Number;
        _html.Append("<sup><a class=\"fn\" id=\"r" + n + "\" href=\"#s" + n + "\">" + n + "</a></sup>");
    }

    public string FinalizeBody()
    {
        if (_notes.Count > 0)
        {
            Write("<section class=\"sources\" aria-labelledby=\"sources\">\r\n<h3 class=\"sec\" id=\"sources\">Sources</h3>\r\n<ol class=\"src\">\r\n");
            foreach (var note in _notes)
                Write("<li id=\"s" + note.Number + "\" value=\"" + note.Number + "\">" + note.Text() +
                      " <a class=\"fn-back\" href=\"#r" + note.Number + "\" aria-label=\"Back to the text\">&#8617;</a></li>\r\n");
            Write("</ol>\r\n</section>\r\n");
        }
        return _html.ToString();
    }
}
