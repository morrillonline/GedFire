using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>Writes a citation as a footnote, and a note-derived source's own text as body prose.</summary>
internal sealed class SourceWriter
{
    public void WriteAll(IEnumerable<GedSourceRef> sources, WebPage page)
    {
        foreach (var sref in sources)
            Write(sref, page, allowInline: false);
    }

    public void Write(GedSourceRef sref, WebPage page, bool allowInline)
    {
        // DataText (3 DATA/4 TEXT) is the citation's own annotation. NoCitation suppresses the source's
        // bibliographic text, leaving only that annotation (the "Personal note" pseudo-source, whose NOTE is boilerplate).
        string body = sref.DataText.Trim();
        string citation = sref.NoCitation ? "" : SourceCitationText.Reference(sref);

        // Everything a citation says comes from the file, so all of it is escaped: none of it is markup.
        if (allowInline && sref.IsNote)
        {
            if (body.Length > 0) page.Write(LineBreaks(Escape(body)) + " ");
        }
        else if (body.Length > 0)
        {
            if (citation.Length > 0) citation += " ";
            citation += body;
        }

        citation = AppendCommentary(citation, sref.Commentary.Trim());
        if (citation.Length > 0)
            page.AddFootnote(Escape(citation));
    }

    // The author's commentary follows the source and its extract. The verbatim extract is left as written,
    // so a sentence break is supplied before the commentary.
    static string AppendCommentary(string citation, string commentary)
    {
        if (commentary.Length == 0) return citation;
        if (citation.Length > 0) citation += citation[^1] is '.' or '!' or '?' or '"' or '”' or ')' ? " " : ". ";
        return citation + commentary;
    }
}
