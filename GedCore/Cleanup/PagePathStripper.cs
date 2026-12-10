using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace GedCore.Cleanup;

/// <summary>A citation page the cleanup rewrites: the part it removes and the page left.</summary>
public sealed record StrippedPage(string Record, string Structure, string Source, string Page, int? Quay, string Part, string NewPage);

/// <summary>A citation page holding banned text that the cleanup leaves alone, and why.</summary>
public sealed record KeptPage(string Record, string Structure, string Source, string Page, int? Quay, string Reason);

public sealed record PageStripTotals(int Rewritten, IReadOnlyDictionary<string, int> LeftAlone);

/// <summary>Every citation page holding banned text: those the changeset rewrites, and those it leaves alone.</summary>
public sealed record PageStripReport(IReadOnlyList<StrippedPage> Rewritten, IReadOnlyList<KeptPage> LeftAlone, PageStripTotals Totals);

/// <summary>The drafted changeset, made only of deleteCitationPagePart ops, and its report.</summary>
public sealed record PageStripResult(JsonObject Changeset, PageStripReport Report);

/// <summary>
/// Drafts the removal of local paths holding banned text, such as a cache path, from the pages of the citations of
/// people and families: the part of each page that holds the path (a parenthesis, or a segment set off by a semicolon,
/// or a trailing one set off by a comma), with its separator, and nothing else. Banned text in no path, such as a file
/// number that looks like a record id, or in a web address, is left alone: only a path is provably not evidence.
/// </summary>
public static class PagePathStripper
{
    public const string NotAPath = "the banned text is in no local path";
    public const string NotSeparable = "the banned text is not a separable part of the page";
    public const string WholePage = "the whole page is banned";
    public const string SeveralParts = "banned text in more than one part of the page";
    public const string SamePageTwice = "another citation the op searches has the same page";
    public const string BadQuay = QuotationStripper.BadQuay;
    public const string Garbled = QuotationStripper.Garbled;

    public static PageStripResult Draft(GedDocument document, IReadOnlyList<Regex> banned)
    {
        var rewritten = new List<(HeldCitation Held, string Part)>();
        var kept = new List<KeptPage>();
        foreach (var held in HeldCitations.In(document).Where(h => h.Page is { } page && banned.Any(b => b.IsMatch(page))))
        {
            var (part, reason) = Judge(document, held, banned);
            if (reason is null) rewritten.Add((held, part!));
            else kept.Add(new KeptPage(held.Site.Record, held.Site.Label, held.Source, held.Page!, held.Quay, reason));
        }

        var report = new PageStripReport(
            [.. rewritten.Select(r => new StrippedPage(r.Held.Site.Record, r.Held.Site.Label, r.Held.Source, r.Held.Page!,
                r.Held.Quay, r.Part, BannedPagePart.Without(r.Held.Page!, r.Part)))],
            kept,
            new PageStripTotals(rewritten.Count,
                kept.GroupBy(k => k.Reason).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count())));
        return new PageStripResult(Changeset(document, rewritten), report);
    }

    static (string? Part, string? Reason) Judge(GedDocument document, HeldCitation held, IReadOnlyList<Regex> banned)
    {
        var (part, reason) = BannedPagePart.Find(held.Page!, banned);
        if (reason is not null) return (null, reason);
        if (held.Site.Unaddressable is { } unaddressable) return (null, unaddressable);
        if (held.Quay is < 0 or > 3) return (null, BadQuay);
        if (HeldCitations.SelectedWith(document, held.Site, held.Source, held.Page, held.Quay).Count != 1) return (null, SamePageTwice);
        string?[] strings = [held.Page, part, held.Site.Note, held.Site.Match?.Text, held.Site.Match?.Date, held.Site.Match?.Place];
        if (strings.Any(s => GarbledText.Find(s) is not null)) return (null, Garbled);
        return (part, null);
    }

    static JsonObject Changeset(GedDocument document, List<(HeldCitation Held, string Part)> rewritten)
    {
        var items = new JsonArray();
        foreach (var byRecord in rewritten.GroupBy(r => r.Held.Site.Record))
            items.Add(new JsonObject
            {
                ["item"] = items.Count + 1,
                ["target"] = CleanupTarget.Label(document.ByXref[byRecord.Key], "citation pages"),
                ["ops"] = new JsonArray([.. byRecord.Select(r => (JsonNode)Op(r.Held, r.Part))]),
            });
        return new JsonObject { ["proposal"] = "strip-page-paths", ["items"] = items };
    }

    static JsonObject Op(HeldCitation held, string part)
    {
        var op = CleanupTarget.Address("deleteCitationPagePart", held.Site, held.Source, held.Page, held.Quay);
        op["part"] = part;
        return op;
    }
}

/// <summary>The one part of a citation page that holds its banned text, separator included.</summary>
internal static class BannedPagePart
{
    /// <summary>The part to remove, or why there is none that leaves a clean page.</summary>
    public static (string? Part, string? Reason) Find(string page, IReadOnlyList<Regex> banned)
    {
        var hit = banned.SelectMany(b => b.Matches(page)).Where(m => InLocalPath(page, m)).MinBy(m => m.Index);
        if (hit is null) return (null, PagePathStripper.NotAPath);

        var span = Parenthesized(page, hit) ?? Segment(page, hit, ';', interior: true) ?? Segment(page, hit, ',', interior: false);
        if (span is null) return (null, IsOneWord(page) ? PagePathStripper.WholePage : PagePathStripper.NotSeparable);
        var (start, end) = span.Value;
        string part = page[start..end];
        if (page.IndexOf(part, start + 1, StringComparison.Ordinal) >= 0 || page.IndexOf(part, StringComparison.Ordinal) != start)
            return (null, PagePathStripper.NotSeparable);
        string left = Without(page, part);
        if (left.Trim().Length == 0) return (null, PagePathStripper.WholePage);
        if (banned.Any(b => b.IsMatch(left))) return (null, PagePathStripper.SeveralParts);
        return (part, null);
    }

    /// <summary>The page with its first occurrence of <paramref name="part"/> removed.</summary>
    public static string Without(string page, string part)
    {
        int at = page.IndexOf(part, StringComparison.Ordinal);
        return at < 0 ? page : page.Remove(at, part.Length);
    }

    // "(…)" around the hit, with the spaces before it (or, at the start of the page, after it).
    static (int, int)? Parenthesized(string page, Match hit)
    {
        int open = page.LastIndexOf('(', hit.Index);
        if (open < 0 || page.IndexOf(')', open, hit.Index - open) >= 0) return null;
        int close = page.IndexOf(')', hit.Index);
        if (close < 0 || page.IndexOf('(', hit.Index, close - hit.Index) >= 0) return null;
        return WithSpaces(page, open, close + 1);
    }

    // The segment set off by the separator that holds the hit: with the separator before it, or, when it comes first,
    // the one after it. A comma ends a segment only at the end of the page, since a path may hold one.
    static (int, int)? Segment(string page, Match hit, char separator, bool interior)
    {
        int before = page.LastIndexOf(separator, hit.Index);
        int after = page.IndexOf(separator, hit.Index + hit.Length);
        if (before < 0 && after < 0) return null;
        if (!interior && after >= 0) return null;
        if (before >= 0) return WithSpaces(page, before, after < 0 ? page.Length : after);
        int end = after + 1;
        while (end < page.Length && page[end] == ' ') end++;
        return (0, end);
    }

    // Banned text is removed only when it is itself a stretch of a local path, folders and all, in a word that is not
    // a web address; a banned file number or id in a locator is not a path.
    static bool InLocalPath(string page, Match hit)
    {
        if (hit.Value.IndexOfAny(['/', '\\']) < 0) return false;
        int start = hit.Index, end = hit.Index + hit.Length;
        while (start > 0 && !char.IsWhiteSpace(page[start - 1])) start--;
        while (end < page.Length && !char.IsWhiteSpace(page[end])) end++;
        return !page[start..end].Contains("://", StringComparison.Ordinal);
    }

    static bool IsOneWord(string page) => !page.Trim().Any(char.IsWhiteSpace);

    static (int, int) WithSpaces(string page, int start, int end)
    {
        while (start > 0 && page[start - 1] == ' ') start--;
        if (start == 0)
            while (end < page.Length && page[end] == ' ') end++;
        return (start, end);
    }
}
