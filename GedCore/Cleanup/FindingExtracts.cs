using GedCore.Drafting;

namespace GedCore.Cleanup;

/// <summary>
/// The findings' extracts by the source and page their citations name, so a held quotation can be traced to the
/// findings it was copied from.
/// </summary>
internal sealed class FindingExtracts
{
    /// <summary>The separator the drafter once joined the quotations of one citation with.</summary>
    public const string Separator = " … ";

    readonly Dictionary<(string Source, string Page), List<DraftFinding>> _byPage = [];
    readonly Dictionary<string, string> _sourceOf = new(StringComparer.Ordinal);

    public FindingExtracts(IEnumerable<DraftFinding> findings, ISourceCatalog catalog)
    {
        foreach (var finding in findings)
        {
            if (finding.Source.Locator is not { } locator || SourcePlan.ExistingSource(finding, catalog) is not { } source) continue;
            _sourceOf[finding.Id] = source;
            var key = (source, locator.Trim());
            if (!_byPage.TryGetValue(key, out var onPage)) _byPage[key] = onPage = [];
            onPage.Add(finding);
        }
    }

    /// <summary>The source xref a finding's citations name.</summary>
    public string SourceOf(DraftFinding finding) => _sourceOf[finding.Id];

    /// <summary>
    /// The findings of the page whose extracts hold every part of <paramref name="text"/> word for word, or the reason
    /// the text is not theirs.
    /// </summary>
    public (IReadOnlyList<DraftFinding> Findings, string? Reason) Quoting(string source, string page, string text)
    {
        if (!_byPage.TryGetValue((source, page.Trim()), out var onPage)) return ([], QuotationStripper.NoFinding);

        var whole = onPage.Where(f => f.Extract.Contains(text, StringComparison.Ordinal)).ToList();
        if (whole.Count > 0) return (whole, null);

        var quoting = new List<DraftFinding>();
        foreach (string part in text.Split(Separator).Where(p => p.Trim().Length > 0))
        {
            var holding = onPage.Where(f => f.Extract.Contains(part, StringComparison.Ordinal)).ToList();
            if (holding.Count == 0) return ([], QuotationStripper.NotInExtract);
            quoting.AddRange(holding.Where(f => !quoting.Contains(f)));
        }
        return quoting.Count > 0 ? (quoting, null) : ([], QuotationStripper.NotInExtract);
    }
}
