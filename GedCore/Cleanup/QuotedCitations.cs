using GedCore.Apply;

namespace GedCore.Cleanup;

/// <summary>
/// Where a held citation sits, addressed as a citation op addresses it: a fact (with the selector that picks that instance
/// alone), a note (by its text), or a family's own citations. <see cref="Unaddressable"/> says why no op can reach it.
/// </summary>
public sealed record CitationSite(string Record, string Label)
{
    public string? Fact { get; init; }
    public FactMatch? Match { get; init; }
    public string? Note { get; init; }
    public bool RecordLevel { get; init; }
    public string? Unaddressable { get; init; }
}

/// <summary>One quoted text (a DATA.TEXT) of a held citation of a source.</summary>
public sealed record QuotedCitation(CitationSite Site, GedRecord Structure, string Source, string? Page, int? Quay, string Text);

/// <summary>Every quoted text the citations of a document's people and families hold, with where each sits.</summary>
internal static class QuotedCitations
{
    const int NoteLabelLength = 40;

    public static IEnumerable<QuotedCitation> In(GedDocument document) =>
        document.Records.Where(r => r.Xref is not null && r.Tag is "INDI" or "FAM").SelectMany(OnRecord);

    static IEnumerable<QuotedCitation> OnRecord(GedRecord record) =>
        from citation in Descendants(record)
        where citation.Tag == "SOUR" && citation.IsPointerValue && !citation.IsVoidPointer
        from text in DeleteCitationTextOp.TextsOf(citation)
        select new QuotedCitation(SiteOf(record, citation.Parent!), citation.Parent!, citation.Value,
            citation.FirstChild("PAGE")?.Value, CitationReconciler.QuayOf(citation), text.FullValue());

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

    // The fact alone when it is the only one of its tag; otherwise the value, date and place that pick it out.
    static CitationSite FactSite(GedRecord record, GedRecord fact)
    {
        var site = new CitationSite(record.Xref!, FactLabel(fact)) { Fact = fact.Tag };
        if (Resolve.Fact(record, fact.Tag, null).Fact == fact) return site;
        var match = new FactMatch(fact.Value.Length > 0 ? fact.Value : null, fact.FirstChild("DATE")?.Value, fact.FirstChild("PLAC")?.Value);
        return Resolve.Fact(record, fact.Tag, match).Fact == fact
            ? site with { Match = match }
            : site with { Unaddressable = $"no value, date and place pick this {fact.Tag} out from the others" };
    }

    static string FactLabel(GedRecord fact) =>
        string.Join(' ', new[] { fact.Tag, fact.Value, fact.FirstChild("DATE")?.Value, fact.FirstChild("PLAC")?.Value }
            .Where(part => !string.IsNullOrEmpty(part)));
}
