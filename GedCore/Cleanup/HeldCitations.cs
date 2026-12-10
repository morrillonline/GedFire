using GedCore.Apply;

namespace GedCore.Cleanup;

/// <summary>
/// Where a held citation sits, addressed as a citation op addresses it: a fact (with the selector that picks it out, or
/// that the facts sharing its value, date and place share), a note (by its text), or a family's own citations.
/// <see cref="Unaddressable"/> says why no op can reach it.
/// </summary>
public sealed record CitationSite(string Record, string Label)
{
    public string? Fact { get; init; }
    public FactMatch? Match { get; init; }
    public string? Note { get; init; }
    public bool RecordLevel { get; init; }
    public string? Unaddressable { get; init; }

    internal CitationAddress Address => new(Record, Fact, Match, Note, RecordLevel);
}

/// <summary>One held citation of a source on a person or family, with where it sits.</summary>
public sealed record HeldCitation(CitationSite Site, GedRecord Citation, string Source, string? Page, int? Quay)
{
    public GedRecord Structure => Citation.Parent!;
}

/// <summary>One quoted text (a DATA.TEXT) of a held citation of a source.</summary>
public sealed record QuotedCitation(CitationSite Site, GedRecord Structure, string Source, string? Page, int? Quay, string Text);

/// <summary>Every citation of a source the people and families of a document hold, with where each sits.</summary>
internal static class HeldCitations
{
    const int NoteLabelLength = 40;

    public static IEnumerable<HeldCitation> In(GedDocument document) =>
        document.Records.Where(r => r.Xref is not null && r.Tag is "INDI" or "FAM").SelectMany(OnRecord);

    /// <summary>Every quoted text those citations hold.</summary>
    public static IEnumerable<QuotedCitation> Quoted(GedDocument document) =>
        from held in In(document)
        from text in DeleteCitationTextOp.TextsOf(held.Citation)
        select new QuotedCitation(held.Site, held.Structure, held.Source, held.Page, held.Quay, text.FullValue());

    /// <summary>The citations an op addressing <paramref name="site"/> with this source, page and grade selects among.</summary>
    public static List<GedRecord> SelectedWith(GedDocument document, CitationSite site, string source, string? page, int? quay) =>
        CitationSelection.Selected(site.Address.Structures(document.ByXref[site.Record]), source, page, quay);

    static IEnumerable<HeldCitation> OnRecord(GedRecord record) =>
        from citation in Descendants(record)
        where citation.Tag == "SOUR" && citation.IsPointerValue && !citation.IsVoidPointer
        select new HeldCitation(SiteOf(record, citation.Parent!), citation, citation.Value,
            citation.FirstChild("PAGE")?.Value, CitationReconciler.QuayOf(citation));

    static IEnumerable<GedRecord> Descendants(GedRecord node) =>
        node.Children.SelectMany(child => Descendants(child).Prepend(child));

    static CitationSite SiteOf(GedRecord record, GedRecord structure)
    {
        string xref = record.Xref!;
        if (structure == record)
            return record.Tag == "FAM"
                ? new CitationSite(xref, "family record") { RecordLevel = true }
                : new CitationSite(xref, "person record") { Unaddressable = "a person's own citation" };
        if (structure.Parent != record)
            return new CitationSite(xref, $"{structure.Parent!.Tag}.{structure.Tag}") { Unaddressable = $"a citation under {structure.Parent.Tag}.{structure.Tag}" };
        if (structure.IsPointerValue)
            return new CitationSite(xref, structure.Tag) { Unaddressable = $"a citation under a {structure.Tag} pointer" };
        return structure.Tag == "NOTE" ? NoteSite(record, structure) : FactSite(record, structure);
    }

    static CitationSite NoteSite(GedRecord record, GedRecord note)
    {
        string text = note.FullValue();
        string label = text.Length > NoteLabelLength ? $"note \"{text[..NoteLabelLength]}…\"" : $"note \"{text}\"";
        var site = new CitationSite(record.Xref!, label) { Note = text };
        return text.Trim().Length > 0 && record.ChildrenByTag("NOTE").First(n => n.FullValue() == text) == note
            ? site
            : site with { Unaddressable = "a note whose text another note of the record also has" };
    }

    // The fact alone when it is the only one of its tag; otherwise the value, date and place that pick it out. When those
    // match other facts too, the op seeks the citation across them all, so its own fields must pick it out.
    static CitationSite FactSite(GedRecord record, GedRecord fact)
    {
        var site = new CitationSite(record.Xref!, FactLabel(fact)) { Fact = fact.Tag };
        if (Resolve.Fact(record, fact.Tag, null).Fact == fact) return site;
        var match = new FactMatch(fact.Value.Length > 0 ? fact.Value : null, fact.FirstChild("DATE")?.Value, fact.FirstChild("PLAC")?.Value);
        return match is { Text: null, Date: null, Place: null } ? site : site with { Match = match };
    }

    static string FactLabel(GedRecord fact) =>
        string.Join(' ', new[] { fact.Tag, fact.Value, fact.FirstChild("DATE")?.Value, fact.FirstChild("PLAC")?.Value }
            .Where(part => !string.IsNullOrEmpty(part)));
}
