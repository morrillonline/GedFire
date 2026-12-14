using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using GedCore.Apply;
using GedCore.Drafting;

namespace GedCore.Cleanup;

/// <summary>A citation whose quoted text the cleanup removes, with the findings the text was copied from and the rule that found them.</summary>
public sealed record StrippedQuotation(
    string Record, string Structure, string Source, string? Page, int? Quay, IReadOnlyList<string> Findings, int Characters, string Rule);

/// <summary>A citation whose quoted text the cleanup leaves in the tree, and why; for text not in the extract, where it parts from it.</summary>
public sealed record KeptQuotation(string Record, string Structure, string Source, string? Page, int? Quay, int Characters, string Reason)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QuotationDivergence? Divergence { get; init; }
}

public sealed record QuotationStripTotals(int Stripped, int Characters, IReadOnlyDictionary<string, int> LeftAlone);

/// <summary>Every quoted citation text the document holds: those the changeset strips, and those it leaves alone.</summary>
public sealed record QuotationStripReport(
    IReadOnlyList<StrippedQuotation> Stripped, IReadOnlyList<KeptQuotation> LeftAlone, QuotationStripTotals Totals);

/// <summary>The drafted changeset, made only of deleteCitationText ops, and its report.</summary>
public sealed record QuotationStripResult(JsonObject Changeset, QuotationStripReport Report);

/// <summary>
/// Drafts the one-time removal of the quoted text findings put into the tree: every citation of a person or family
/// whose DATA.TEXT is, whole or part for part, in a finding's extract loses that text, and nothing else. The finding is
/// one of the citation's source and page, one of its page under another source title, or, for a text of at least
/// <see cref="FindingExtracts.MinTextLength"/> characters in each part, any finding. The changeset is reviewed,
/// validated and applied like any other; the findings keep their extracts.
/// </summary>
public static class QuotationStripper
{
    public const string NoPage = "no page";
    public const string NoFinding = "no finding";
    public const string NotInExtract = "text not in the extract";
    public const string TooShort = "shorter than min-length";
    public const string Garbled = "garbled text";
    public const string QuotedTwice = "quoted twice on one structure";
    public const string Blank = "blank text";
    public const string BadQuay = "QUAY outside 0 to 3";
    public const string PersonalNote = "Personal note source";

    /// <summary>The rules that trace a quotation to a finding: its source and page, its page alone, or its text alone.</summary>
    public const string ByTitleAndPage = "title and page";
    public const string ByPage = "page";
    public const string ByText = "text";

    /// <summary>A text matched by its words alone, its page and source aside, is at least this long, and so is each part.</summary>
    public const int MinTextLength = FindingExtracts.MinTextLength;

    /// <param name="minLength">Quoted texts shorter than this many characters are left alone.</param>
    public static QuotationStripResult Draft(GedDocument document, IReadOnlyList<DraftFinding> findings, ISourceCatalog catalog, int minLength = 0)
    {
        var extracts = new FindingExtracts(findings, catalog);
        var personalNotes = PersonalNoteSources(document);

        var stripped = new List<(QuotedCitation Quotation, QuotationMatch Match)>();
        var kept = new List<KeptQuotation>();
        foreach (var quotation in HeldCitations.Quoted(document))
        {
            var match = Judge(document, quotation, extracts, personalNotes, minLength);
            if (match.Reason is null) stripped.Add((quotation, match));
            else kept.Add(new KeptQuotation(quotation.Site.Record, quotation.Site.Label, quotation.Source, quotation.Page,
                quotation.Quay, quotation.Text.Length, match.Reason) { Divergence = match.Divergence });
        }

        var report = new QuotationStripReport(
            [.. stripped.Select(s => new StrippedQuotation(s.Quotation.Site.Record, s.Quotation.Site.Label, s.Quotation.Source,
                s.Quotation.Page, s.Quotation.Quay, [.. s.Match.Findings.Select(f => f.Id)], s.Quotation.Text.Length, s.Match.Rule!))],
            kept,
            new QuotationStripTotals(stripped.Count, stripped.Sum(s => s.Quotation.Text.Length),
                kept.GroupBy(k => k.Reason).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count())));
        return new QuotationStripResult(
            Changeset(document, [.. stripped.Select(s => (s.Quotation, s.Match.Findings))], extracts), report);
    }

    static QuotationMatch Judge(
        GedDocument document, QuotedCitation quotation, FindingExtracts extracts, IReadOnlySet<string> personalNotes, int minLength)
    {
        if (quotation.Text.Trim().Length == 0) return QuotationMatch.LeftAlone(Blank);
        if (personalNotes.Contains(quotation.Source)) return QuotationMatch.LeftAlone(PersonalNote);
        var match = extracts.Quoting(quotation.Source, quotation.Page, quotation.Text);
        if (match.Reason is not null) return match;
        if (quotation.Text.Length < minLength) return QuotationMatch.LeftAlone(TooShort);
        if (quotation.Site.Unaddressable is { } unaddressable) return QuotationMatch.LeftAlone(unaddressable);
        if (quotation.Quay is < 0 or > 3) return QuotationMatch.LeftAlone(BadQuay);
        if (!SelectsOne(document, quotation)) return QuotationMatch.LeftAlone(QuotedTwice);
        if (Strings(quotation).Any(s => GarbledText.Find(s) is not null)) return QuotationMatch.LeftAlone(Garbled);
        return match;
    }

    // Whether the op this quotation drafts would select it alone: no other citation it searches quotes the same text.
    static bool SelectsOne(GedDocument document, QuotedCitation quotation) =>
        HeldCitations.SelectedWith(document, quotation.Site, quotation.Source, quotation.Page, quotation.Quay)
            .SelectMany(DeleteCitationTextOp.TextsOf).Count(t => t.FullValue() == quotation.Text) == 1;

    // The sources whose NOTE marks them NOCITATION, as the "Personal note" source is: research prose, never a finding's copy.
    static HashSet<string> PersonalNoteSources(GedDocument document) =>
        [.. document.Records.Where(r => r.Tag == "SOUR" && r.Xref is not null && r.ChildrenByTag("NOTE").Any(IsNoCitation))
            .Select(r => r.Xref!)];

    static bool IsNoCitation(GedRecord note)
    {
        FtmCitationText.ParseSourceNote(note.FullValue(), out bool noCitation, out _);
        return noCitation;
    }

    // The strings the op carries; the changeset refuses one that is garbled.
    static IEnumerable<string?> Strings(QuotedCitation quotation) =>
        [quotation.Text, quotation.Page, quotation.Site.Note, quotation.Site.Match?.Text, quotation.Site.Match?.Date, quotation.Site.Match?.Place];

    // One item per record, in document order, and a findings table holding the evidence each op names.
    static JsonObject Changeset(
        GedDocument document, List<(QuotedCitation Quotation, IReadOnlyList<DraftFinding> Findings)> stripped, FindingExtracts extracts)
    {
        var items = new JsonArray();
        foreach (var byRecord in stripped.GroupBy(s => s.Quotation.Site.Record))
            items.Add(new JsonObject
            {
                ["item"] = items.Count + 1,
                ["target"] = CleanupTarget.Label(document.ByXref[byRecord.Key], "finding quotations"),
                ["ops"] = new JsonArray([.. byRecord.Select(s => (JsonNode)Op(s.Quotation, s.Findings))]),
            });

        var table = stripped.SelectMany(s => s.Findings).DistinctBy(f => f.Id)
            .Select(f => (JsonNode)FindingEvidence.DescribeCited(f, extracts.SourceOf(f), []));
        return new JsonObject
        {
            ["proposal"] = "strip-finding-quotations",
            ["items"] = items,
            ["findings"] = new JsonArray([.. table]),
        };
    }

    static JsonObject Op(QuotedCitation quotation, IReadOnlyList<DraftFinding> findings)
    {
        var op = CleanupTarget.Address("deleteCitationText", quotation.Site, quotation.Source, quotation.Page, quotation.Quay);
        op["text"] = quotation.Text;
        op["findings"] = new JsonArray([.. findings.Select(f => (JsonNode)f.Id)]);
        return op;
    }
}

/// <summary>What the cleanups write the same way: an item's label, and the address of the one citation an op selects.</summary>
internal static class CleanupTarget
{
    // The changeset refuses a garbled string anywhere in an item, so a garbled name is left out of the label.
    public static string Label(GedRecord record, string what) =>
        record.FirstChild("NAME")?.FullValue() is { Length: > 0 } name && GarbledText.Find(name) is null
            ? $"{record.Xref} {name}: {what}"
            : $"{record.Xref}: {what}";

    public static JsonObject Address(string kind, CitationSite site, string source, string? page, int? quay)
    {
        var op = new JsonObject { ["op"] = kind, ["record"] = site.Record };
        if (site.Fact is not null) op["fact"] = site.Fact;
        if (site.Match is { } match) op["match"] = Selector(match);
        if (site.Note is not null) op["note"] = site.Note;
        if (site.RecordLevel) op["recordLevel"] = true;
        op["source"] = source;
        if (page is not null) op["page"] = page;
        if (quay is { } grade) op["quay"] = grade;
        return op;
    }

    static JsonObject Selector(FactMatch match)
    {
        var selector = new JsonObject();
        if (match.Text is not null) selector["value"] = match.Text;
        if (match.Date is not null) selector["date"] = match.Date;
        if (match.Place is not null) selector["place"] = match.Place;
        return selector;
    }
}
