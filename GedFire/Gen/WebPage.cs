using System.Text;

namespace GedFire.Gen;

/// <summary>
/// A page under construction: its HTML and its footnotes. Each [n] marker in the body links to its entry in the Sources
/// list printed at the end, and each entry links back to its marker; the template may also preview an entry on hover.
/// </summary>
public sealed class WebPage
{
    sealed class FootnoteEntry
    {
        public int            Position;
        public int            Number;   // footnote number used in the body sup href
        public string         Text = ""; // citation text only — no sup tag
        public FootnoteEntry? Next;
        public string AllText() =>
            Next != null ? Text + " See also " + Next.AllText() : Text;
    }

    readonly StringBuilder _html = new();
    readonly List<FootnoteEntry> _footnotes = new();
    int _position;

    public string Url            { get; init; } = "";
    public int    FootnoteNumber { get; private set; }

    public void Write(string txt)
    {
        _html.Append(txt);
        _position = _html.Length;
    }

    public void AddFootnote(string txt)
    {
        FootnoteNumber++;
        int n   = FootnoteNumber;
        string sup = "<sup><a class=\"fn\" id=\"r" + n + "\" href=\"#s" + n + "\">[" + n + "]</a></sup>";

        var existing = _footnotes.FirstOrDefault(f => f.Position == _position);
        if (existing != null)
        {
            // Chained at one position: no sup in the body, and the number is still consumed so numbering skips.
            var chained = new FootnoteEntry { Position = _position, Number = n, Text = txt };
            chained.Next  = existing.Next;
            existing.Next = chained;
            return;
        }

        var entry = new FootnoteEntry { Position = _position, Number = n, Text = txt };
        _html.Append(sup);
        _footnotes.Add(entry);
    }

    public string FinalizeBody()
    {
        if (_footnotes.Count > 0)
        {
            Write("<section class=\"sources\" aria-labelledby=\"sources\">\r\n<h3 class=\"sec\" id=\"sources\">Sources</h3>\r\n<ol class=\"src\">\r\n");
            foreach (var f in _footnotes)
                Write("<li id=\"s" + f.Number + "\" value=\"" + f.Number + "\">" + f.AllText() +
                      " <a class=\"fn-back\" href=\"#r" + f.Number + "\" aria-label=\"Back to the text\">&#8617;</a></li>\r\n");
            Write("</ol>\r\n</section>\r\n");
        }
        return _html.ToString();
    }
}
