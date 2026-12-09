using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>Writes a citation as a footnote.</summary>
internal sealed class SourceWriter
{
    public void WriteAll(IEnumerable<GedSourceRef> sources, WebPage page)
    {
        foreach (var sref in sources)
            WriteFootnote(sref, page, annotation: sref.DataText.Trim());
    }

    /// <summary>The footnotes of the sources a person's name cites, for the caller to place right after the name.</summary>
    public void WriteNameCitations(GedIndividual indi, WebPage page) =>
        WriteAll(indi.NameSources.Where(s => !s.IsNote), page);

    /// <summary>The footnote of a note source whose own text the caller prints as prose, so the footnote leaves it out.</summary>
    public void WriteProseFootnote(GedSourceRef sref, WebPage page) => WriteFootnote(sref, page, annotation: "");

    // The annotation is the citation's own DATA.TEXT. NoCitation suppresses the source's bibliographic text,
    // leaving only that annotation (the "Personal note" pseudo-source, whose NOTE is boilerplate).
    static void WriteFootnote(GedSourceRef sref, WebPage page, string annotation)
    {
        string citation = sref.NoCitation ? "" : SourceCitationText.Reference(sref);
        if (annotation.Length > 0)
            citation += (citation.Length > 0 ? " " : "") + annotation;

        citation = AppendCommentary(citation, sref.Commentary.Trim());
        // Everything a citation says comes from the file, so all of it is escaped: none of it is markup.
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
