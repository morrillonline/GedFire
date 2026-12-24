using System.Text.RegularExpressions;
using GedCore;

namespace GedFire.Gen;

/// <summary>
/// A citation's parts: the description of its source, the title in it set in italics (a published work's), the location,
/// the item read there and its web address.
/// </summary>
internal sealed record CitationText(string Head, string? ItalicTitle, string Page, string Item = "", string Url = "")
{
    /// <summary>The reference as far as the location.</summary>
    public string Lead => Join(Head, Page);

    /// <summary>What follows the location, closing the sentence; empty when the citation says nothing.</summary>
    public string Tail
    {
        get
        {
            string text = Join(Join(Lead, Item), Url);
            if (text.Length > 0 && !text.EndsWith('.')) text += ".";
            return text[Lead.Length..];
        }
    }

    public static string Join(string first, string second) =>
        first.Length == 0 ? second : second.Length == 0 ? first : first + ", " + second;
}

/// <summary>
/// Builds the bibliographic text of a citation, as Chicago writes notes: the full reference the first time a source is
/// cited on a page, and a short form (the source's ABBR, else surname and short title, then location) after that.
/// </summary>
internal static partial class SourceCitationText
{
    public static CitationText Reference(GedSourceRef sref)
    {
        bool fromFields = sref.Note.Length == 0 || ComposedSourceNote.Restates(sref.Note, sref.Title, sref.Publication);
        return new(fromFields ? FromFields(sref) : FromPreformattedNote(sref), PublishedTitle(sref, sref.Title),
            BarePage(sref.Page), Item(sref), sref.Url);
    }

    /// <summary>The title of the item read, without its closing period.</summary>
    public static string Item(GedSourceRef sref) => sref.UrlTitle.Trim().TrimEnd('.');

    /// <summary>The short form of a later citation of the source, or null when the source has no title to shorten.</summary>
    public static CitationText? Short(GedSourceRef sref)
    {
        string page = BarePage(sref.Page);
        if (sref.Abbreviation.Trim().TrimEnd('.') is { Length: > 0 } abbreviation)
            return new(abbreviation, PublishedTitle(sref, TitleWithin(abbreviation, sref.Title)), page);
        if (sref.ShortCitation.Length > 0)
            return new(sref.ShortCitation.Trim().TrimEnd('.'), null, page);
        if (sref.Title.Length == 0) return null;

        string title = ShortTitle(sref.Title);
        // The author is named only when the full reference opens with them; an imported note that words them otherwise is followed.
        bool named = Reference(sref).Head.StartsWith(sref.Author.Trim() + ",", StringComparison.Ordinal);
        string surname = named ? AuthorSurname.Of(sref.Author) : "";
        return new(surname.Length > 0 ? surname + ", " + title : title, PublishedTitle(sref, title), page);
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

    // The leading article, a subtitle, a parenthetical and a trailing place are dropped.
    static string ShortTitle(string title)
    {
        string text = WithoutArticle(title);
        int cut = text.IndexOfAny([':', '(']);
        if (cut > 0) text = text[..cut];
        int comma = text.IndexOf(',');
        // A comma after fewer than three words separates a list, not a place.
        if (comma > 0 && text[..comma].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 3) text = text[..comma];
        text = text.Trim().TrimEnd('.', ',', ';').Trim();
        return text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;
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
        return note.Trim().TrimEnd('.').Trim();
    }

    static string FromFields(GedSourceRef sref)
    {
        string citation = sref.Author.Length > 0 ? sref.Author + ", " : "";
        citation += sref.Title + Imprint(sref.Publication);
        return citation.Trim().TrimEnd(',');
    }

    // "Series 30; Place: Publisher, 1900" names the series outside the parentheses.
    static string Imprint(string publication)
    {
        if (publication.Length == 0) return "";
        return SeriesAndImprint().Match(publication) is { Success: true } match
            ? $", {match.Groups["series"].Value} ({match.Groups["imprint"].Value})"
            : $" ({publication})";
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

    [GeneratedRegex(@"^(?<series>[^;]*\bSeries\b[^;]*); (?<imprint>.+)$")]
    private static partial Regex SeriesAndImprint();
}
