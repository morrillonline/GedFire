using System.Text.Json.Nodes;
using GedCore.Apply;
using GedCore.Drafting;

namespace GedCore.Cleanup;

/// <summary>A citation whose quoted text the cleanup removes, with the findings the text was copied from.</summary>
public sealed record StrippedQuotation(
    string Record, string Structure, string Source, string? Page, int? Quay, IReadOnlyList<string> Findings, int Characters);

/// <summary>A citation whose quoted text the cleanup leaves in the tree, and why.</summary>
public sealed record KeptQuotation(string Record, string Structure, string Source, string? Page, int? Quay, int Characters, string Reason);

public sealed record QuotationStripTotals(int Stripped, int Characters, IReadOnlyDictionary<string, int> LeftAlone);

/// <summary>Every quoted citation text the document holds: those the changeset strips, and those it leaves alone.</summary>
public sealed record QuotationStripReport(
    IReadOnlyList<StrippedQuotation> Stripped, IReadOnlyList<KeptQuotation> LeftAlone, QuotationStripTotals Totals);

/// <summary>The drafted changeset, made only of deleteCitationText ops, and its report.</summary>
public sealed record QuotationStripResult(JsonObject Changeset, QuotationStripReport Report);

/// <summary>
/// Drafts the one-time removal of the quoted text findings put into the tree: every citation of a person or family
/// whose DATA.TEXT is, part for part, in the extract of a finding of the same source and page loses that text, and
/// nothing else. The changeset is reviewed, validated and applied like any other; the findings keep their extracts.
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

    /// <param name="minLength">Quoted texts shorter than this many characters are left alone.</param>
    public static QuotationStripResult Draft(GedDocument document, IReadOnlyList<DraftFinding> findings, ISourceCatalog catalog, int minLength = 0)
    {
        var extracts = new FindingExtracts(findings, catalog);
        var quoted = QuotedCitations.In(document).ToList();
        var repeated = quoted.GroupBy(q => (q.Structure, q.Source, q.Page, q.Quay, q.Text)).Where(g => g.Count() > 1)
            .SelectMany(g => g).ToHashSet();

        var stripped = new List<(QuotedCitation Quotation, IReadOnlyList<DraftFinding> Findings)>();
        var kept = new List<KeptQuotation>();
        foreach (var quotation in quoted)
        {
            var (from, reason) = Judge(quotation, extracts, repeated.Contains(quotation), minLength);
            if (reason is null) stripped.Add((quotation, from));
            else kept.Add(new KeptQuotation(quotation.Site.Record, quotation.Site.Label, quotation.Source, quotation.Page,
                quotation.Quay, quotation.Text.Length, reason));
        }

        var report = new QuotationStripReport(
            [.. stripped.Select(s => new StrippedQuotation(s.Quotation.Site.Record, s.Quotation.Site.Label, s.Quotation.Source,
                s.Quotation.Page, s.Quotation.Quay, [.. s.Findings.Select(f => f.Id)], s.Quotation.Text.Length))],
            kept,
            new QuotationStripTotals(stripped.Count, stripped.Sum(s => s.Quotation.Text.Length),
                kept.GroupBy(k => k.Reason).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count())));
        return new QuotationStripResult(Changeset(document, stripped, extracts), report);
    }

    static (IReadOnlyList<DraftFinding> Findings, string? Reason) Judge(
        QuotedCitation quotation, FindingExtracts extracts, bool repeated, int minLength)
    {
        if (quotation.Page is null) return ([], NoPage);
        if (quotation.Text.Trim().Length == 0) return ([], Blank);
        var (findings, reason) = extracts.Quoting(quotation.Source, quotation.Page, quotation.Text);
        if (reason is not null) return ([], reason);
        if (quotation.Text.Length < minLength) return ([], TooShort);
        if (quotation.Site.Unaddressable is { } unaddressable) return ([], unaddressable);
        if (quotation.Quay is < 0 or > 3) return ([], BadQuay);
        if (repeated) return ([], QuotedTwice);
        if (Strings(quotation).Any(s => GarbledText.Find(s) is not null)) return ([], Garbled);
        return (findings, null);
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
                ["target"] = Target(document.ByXref[byRecord.Key]),
                ["ops"] = new JsonArray([.. byRecord.Select(s => (JsonNode)Op(s.Quotation, s.Findings))]),
            });

        var table = stripped.SelectMany(s => s.Findings).DistinctBy(f => f.Id)
            .Select(f => (JsonNode)FindingEvidence.DescribeCited(f, extracts.SourceOf(f)));
        return new JsonObject
        {
            ["proposal"] = "strip-finding-quotations",
            ["items"] = items,
            ["findings"] = new JsonArray([.. table]),
        };
    }

    // The changeset refuses a garbled string anywhere in an item, so a garbled name is left out of the label.
    static string Target(GedRecord record) =>
        record.FirstChild("NAME")?.FullValue() is { Length: > 0 } name && GarbledText.Find(name) is null
            ? $"{record.Xref} {name}: finding quotations"
            : $"{record.Xref}: finding quotations";

    static JsonObject Op(QuotedCitation quotation, IReadOnlyList<DraftFinding> findings)
    {
        var site = quotation.Site;
        var op = new JsonObject { ["op"] = "deleteCitationText", ["record"] = site.Record };
        if (site.Fact is not null) op["fact"] = site.Fact;
        if (site.Match is { } match) op["match"] = Selector(match);
        if (site.Note is not null) op["note"] = site.Note;
        if (site.RecordLevel) op["recordLevel"] = true;
        op["source"] = quotation.Source;
        if (quotation.Page is not null) op["page"] = quotation.Page;
        if (quotation.Quay is { } quay) op["quay"] = quay;
        op["text"] = quotation.Text;
        op["findings"] = new JsonArray([.. findings.Select(f => (JsonNode)f.Id)]);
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
