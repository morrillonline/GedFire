using System.Text.RegularExpressions;
using GedCore.Drafting;

namespace GedCore.Cleanup;

/// <summary>Where a quotation left in the tree parts from the extract of the finding of its page that follows it furthest.</summary>
/// <param name="Common">The last few words the citation and the extract share before they part.</param>
/// <param name="Citation">The citation's next few words.</param>
/// <param name="Extract">The extract's next few words.</param>
public sealed record QuotationDivergence(string Finding, string Common, string Citation, string Extract);

/// <summary>The findings a quotation was copied from and the rule that matched it, or why it matched none.</summary>
internal sealed record QuotationMatch(IReadOnlyList<DraftFinding> Findings, string? Rule, string? Reason, QuotationDivergence? Divergence = null)
{
    public static QuotationMatch LeftAlone(string reason, QuotationDivergence? divergence = null) => new([], null, reason, divergence);
}

/// <summary>
/// The findings' extracts, so a held quotation can be traced to the findings it was copied from: first those of the
/// citation's source and page, then those of its page under any source title, and then, for a text long enough not to
/// be a chance phrase, any finding at all.
/// </summary>
internal sealed class FindingExtracts
{
    /// <summary>The separator the drafter once joined the quotations of one citation with.</summary>
    public const string Separator = " … ";

    /// <summary>A text matched by its words alone, its page and source aside, is at least this long, and so is each part.</summary>
    public const int MinTextLength = 40;

    readonly Dictionary<(string Source, string Page), List<DraftFinding>> _bySourcePage = [];
    readonly Dictionary<string, List<DraftFinding>> _byPage = new(StringComparer.Ordinal);
    readonly Dictionary<string, string?> _sourceOf = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> _extracts = new(StringComparer.Ordinal);
    readonly ExtractIndex _all;

    public FindingExtracts(IReadOnlyCollection<DraftFinding> findings, ISourceCatalog catalog)
    {
        foreach (var finding in findings)
        {
            string? source = SourcePlan.ExistingSource(finding, catalog);
            _sourceOf[finding.Id] = source;
            _extracts[finding.Id] = Spacing.Flatten(finding.Extract);
            if (finding.Source.Locator is not { } locator) continue;
            Add(_byPage, locator.Trim(), finding);
            if (source is not null) Add(_bySourcePage, (source, locator.Trim()), finding);
        }
        _all = new ExtractIndex(findings, ExtractOf);
    }

    static void Add<TKey>(Dictionary<TKey, List<DraftFinding>> index, TKey key, DraftFinding finding) where TKey : notnull
    {
        if (!index.TryGetValue(key, out var list)) index[key] = list = [];
        list.Add(finding);
    }

    /// <summary>The source xref a finding's citations name, or null when the document holds none.</summary>
    public string? SourceOf(DraftFinding finding) => _sourceOf[finding.Id];

    // A finding's extract as quotations are compared with it: see Spacing.
    string ExtractOf(DraftFinding finding) => _extracts[finding.Id];

    /// <summary>
    /// The findings whose extracts hold <paramref name="quoted"/> word for word, whole or every part of it, and the rule
    /// that found them; or the reason the text is not theirs.
    /// </summary>
    public QuotationMatch Quoting(string source, string? page, string quoted)
    {
        string text = Spacing.Flatten(quoted);
        var parts = Parts(quoted);
        List<DraftFinding>? onPage = null;
        if (page is not null)
        {
            if (_bySourcePage.TryGetValue((source, page.Trim()), out var titled))
            {
                onPage = titled;
                if (Covering(titled, text, parts) is { Count: > 0 } found) return new(found, QuotationStripper.ByTitleAndPage, null);
            }
            if (_byPage.TryGetValue(page.Trim(), out var paged))
            {
                onPage ??= paged;
                if (Covering(paged, text, parts) is { Count: > 0 } found) return new(found, QuotationStripper.ByPage, null);
            }
        }
        if (text.Length >= MinTextLength && parts.All(p => p.Length >= MinTextLength) && _all.Covering(text, parts) is { Count: > 0 } any)
            return new(any, QuotationStripper.ByText, null);

        if (page is null) return QuotationMatch.LeftAlone(QuotationStripper.NoPage);
        return onPage is null
            ? QuotationMatch.LeftAlone(QuotationStripper.NoFinding)
            : QuotationMatch.LeftAlone(QuotationStripper.NotInExtract, Divergences.Find(onPage, ExtractOf, text, parts));
    }

    static List<string> Parts(string quoted) => [.. quoted.Split(Separator).Select(Spacing.Flatten).Where(p => p.Length > 0)];

    // The findings holding the whole text; failing that, for each part the findings holding it, when every part is held.
    List<DraftFinding> Covering(List<DraftFinding> findings, string text, List<string> parts)
    {
        var whole = findings.Where(f => ExtractOf(f).Contains(text, StringComparison.Ordinal)).ToList();
        if (whole.Count > 0) return whole;

        var quoting = new List<DraftFinding>();
        foreach (string part in parts)
        {
            var holding = findings.Where(f => ExtractOf(f).Contains(part, StringComparison.Ordinal)).ToList();
            if (holding.Count == 0) return [];
            quoting.AddRange(holding.Where(f => !quoting.Contains(f)));
        }
        return quoting;
    }

    /// <summary>Every distinct extract in one string, so a text is sought in all of them by one scan.</summary>
    sealed class ExtractIndex
    {
        const char Boundary = '\0';

        readonly string _joined;
        readonly int[] _starts;
        readonly List<List<DraftFinding>> _owners;

        public ExtractIndex(IEnumerable<DraftFinding> findings, Func<DraftFinding, string> extractOf)
        {
            var byExtract = findings.Where(f => extractOf(f).Length > 0)
                .GroupBy(extractOf, StringComparer.Ordinal).ToList();
            _owners = [.. byExtract.Select(g => g.ToList())];
            _starts = new int[byExtract.Count];
            var joined = new System.Text.StringBuilder();
            for (int i = 0; i < byExtract.Count; i++)
            {
                _starts[i] = joined.Length;
                joined.Append(byExtract[i].Key).Append(Boundary);
            }
            _joined = joined.ToString();
        }

        public List<DraftFinding> Covering(string text, List<string> parts)
        {
            var whole = Holding(text);
            if (whole.Count > 0) return whole;

            var quoting = new List<DraftFinding>();
            foreach (string part in parts)
            {
                var holding = Holding(part);
                if (holding.Count == 0) return [];
                quoting.AddRange(holding.Where(f => !quoting.Contains(f)));
            }
            return quoting;
        }

        List<DraftFinding> Holding(string text)
        {
            var holding = new List<DraftFinding>();
            if (text.Length == 0 || text.Contains(Boundary)) return holding;
            for (int at = _joined.IndexOf(text, StringComparison.Ordinal); at >= 0;)
            {
                int extract = Array.BinarySearch(_starts, at);
                if (extract < 0) extract = ~extract - 1;
                holding.AddRange(_owners[extract]);
                int next = extract + 1 < _starts.Length ? _starts[extract + 1] : _joined.Length;
                at = next < _joined.Length ? _joined.IndexOf(text, next, StringComparison.Ordinal) : -1;
            }
            return holding;
        }
    }
}

/// <summary>Finds where a quotation parts from the extract that follows it furthest.</summary>
internal static class Divergences
{
    const int Words = 4;

    public static QuotationDivergence? Find(
        IReadOnlyList<DraftFinding> findings, Func<DraftFinding, string> extractOf, string text, IReadOnlyList<string> parts)
    {
        int offset = 0;
        foreach (string part in parts)
        {
            int partAt = Math.Max(0, text.IndexOf(part, offset, StringComparison.Ordinal));
            offset = partAt + part.Length;
            if (findings.Any(f => extractOf(f).Contains(part, StringComparison.Ordinal))) continue;

            var (finding, agreed) = findings.Select(f => (Finding: f, Agreed: WholeWords(part, LongestHeldPrefix(extractOf(f), part))))
                .OrderByDescending(x => x.Agreed).First();
            string extract = extractOf(finding);
            int inExtract = agreed == 0 ? 0 : extract.IndexOf(part[..agreed], StringComparison.Ordinal) + agreed;
            int inText = partAt + agreed;
            return new QuotationDivergence(
                finding.Id, Before(text, inText).Trim(), After(text, inText).Trim(), After(extract, inExtract).Trim());
        }
        return null;
    }

    // A shared start cut back to its last whole word, so the two sides part between words.
    static int WholeWords(string part, int agreed)
    {
        if (agreed == part.Length || agreed == 0 || char.IsWhiteSpace(part[agreed - 1]) || char.IsWhiteSpace(part[agreed])) return agreed;
        int space = part.LastIndexOf(' ', agreed - 1);
        return space < 0 ? 0 : space + 1;
    }

    // The length of the longest start of the part the extract holds; a held start's own starts are held too.
    static int LongestHeldPrefix(string extract, string part)
    {
        int low = 0, high = part.Length;
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            if (extract.Contains(part[..mid], StringComparison.Ordinal)) low = mid;
            else high = mid - 1;
        }
        return low;
    }

    static string Before(string text, int at)
    {
        int start = at;
        for (int words = 0; start > 0 && words < Words; words++)
        {
            while (start > 0 && char.IsWhiteSpace(text[start - 1])) start--;
            while (start > 0 && !char.IsWhiteSpace(text[start - 1])) start--;
        }
        return text[start..at];
    }

    static string After(string text, int at)
    {
        int end = at;
        for (int words = 0; end < text.Length && words < Words; words++)
        {
            while (end < text.Length && char.IsWhiteSpace(text[end])) end++;
            while (end < text.Length && !char.IsWhiteSpace(text[end])) end++;
        }
        return text[at..end];
    }
}

/// <summary>
/// Earlier copies of an extract into the tree joined its lines with ". " and closed it with a period, so a quotation is
/// compared with an extract word for word with every run of spacing, and a period before it, read as one space.
/// </summary>
internal static partial class Spacing
{
    [GeneratedRegex(@"\.?\s+")]
    private static partial Regex Break();

    public static string Flatten(string text) => Break().Replace(text, " ").Trim().TrimEnd('.');
}