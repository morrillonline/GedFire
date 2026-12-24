using System.Text.RegularExpressions;

namespace GedFire.Gen;

/// <summary>A citation's text, and the title in it that is set in italics (a published work's), if any.</summary>
internal sealed record CitationText(string Text, string? ItalicTitle);

/// <summary>
/// Builds the bibliographic text of a citation, as Chicago writes notes: the full reference the first time a source is
/// cited on a page, and a short form (the source's ABBR, else author and short title, then page) after that.
/// </summary>
internal static partial class SourceCitationText
{
    public static CitationText Reference(GedSourceRef sref) =>
        new(sref.Note.Length > 0 ? FromPreformattedNote(sref) : FromFields(sref), PublishedTitle(sref, sref.Title));

    /// <summary>The short form of a later citation of the source, or null when the source has no title to shorten.</summary>
    public static CitationText? Short(GedSourceRef sref)
    {
        string page = BarePage(sref.Page);
        if (sref.Abbreviation.Trim().TrimEnd('.') is { Length: > 0 } abbreviation)
            return new(WithPage(abbreviation, page), PublishedTitle(sref, TitleWithin(abbreviation, sref.Title)));
        if (sref.ShortCitation.Length > 0)
            return new(WithPage(sref.ShortCitation.Trim().TrimEnd('.'), page), null);
        if (sref.Title.Length == 0) return null;

        string title = ShortTitle(sref.Title);
        string author = sref.Author.Trim().TrimEnd('.', ',');
        // The author is named only when the full reference opens with them; an imported note that words them otherwise is followed.
        if (!Reference(sref).Text.StartsWith(author + ",", StringComparison.Ordinal)) author = "";
        return new(WithPage(author.Length > 0 ? author + ", " + title : title, page), PublishedTitle(sref, title));
    }

    /// <summary>The page alone, as a sentence of its own; empty when the citation names none.</summary>
    public static string Locator(GedSourceRef sref)
    {
        string page = BarePage(sref.Page);
        return page.Length == 0 || page.EndsWith('.') ? page : page + ".";
    }

    // The longest ending of the abbreviation, taken at a comma, that begins the title; empty when none does.
    static string TitleWithin(string abbreviation, string title)
    {
        string full = WithoutArticle(title);
        for (int start = 0; start >= 0; start = NextPart(abbreviation, start))
        {
            string part = abbreviation[start..];
            string bare = WithoutArticle(part);
            if (full.StartsWith(bare, StringComparison.OrdinalIgnoreCase)
                && (full.Length == bare.Length || !char.IsLetterOrDigit(full[bare.Length])))
                return part;
        }
        return "";
    }

    static int NextPart(string text, int from)
    {
        int comma = text.IndexOf(", ", from, StringComparison.Ordinal);
        return comma < 0 ? -1 : comma + 2;
    }

    static string WithoutArticle(string title) =>
        title.StartsWith("The ", StringComparison.OrdinalIgnoreCase) ? title[4..] : title;

    // A published work's title is italic; an unpublished record's stays roman.
    static string? PublishedTitle(GedSourceRef sref, string title) =>
        sref.Publication.Length > 0 && title.Length > 0 ? title : null;

    static string WithPage(string reference, string page) => page.Length > 0 ? reference + ", " + page + "." : reference + ".";

    // A subtitle or a parenthetical is dropped.
    static string ShortTitle(string title)
    {
        int cut = title.IndexOfAny([':', '(']);
        return (cut > 0 ? title[..cut] : title).Trim().TrimEnd('.', ',', ';').Trim();
    }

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

        return WithPage(note, BarePage(sref.Page));
    }

    static string FromFields(GedSourceRef sref)
    {
        string citation = "";
        if (sref.Author.Length > 0)      citation += sref.Author + ", ";
        if (sref.Title.Length > 0)       citation += sref.Title;
        if (sref.Publication.Length > 0) citation += " (" + sref.Publication + ")";

        string page = BarePage(sref.Page);
        if (page.Length > 0) citation += ", " + page;

        citation = citation.Trim();
        if (citation.Length > 0 && !citation.EndsWith('.'))
            citation += ".";
        return citation;
    }

    // "p. 12" reads "12", and "vol. 2, p. 114" reads "2:114", as Chicago writes a volume and page.
    static string BarePage(string page)
    {
        if (VolumeAndPage().Match(page) is { Success: true } volume)
            return volume.Groups[1].Value + ":" + volume.Groups[2].Value;
        if (page.StartsWith("page ", StringComparison.OrdinalIgnoreCase)) page = page[5..];
        if (page.StartsWith("p. ", StringComparison.OrdinalIgnoreCase)) page = page[3..];
        return page;
    }

    [GeneratedRegex(@"^vol\. (\d+), pp?\. (\d+(?:[-–]\d+)?)$", RegexOptions.IgnoreCase)]
    private static partial Regex VolumeAndPage();
}
