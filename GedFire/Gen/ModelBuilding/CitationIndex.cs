using GedCore;

namespace GedFire.Gen.ModelBuilding;

/// <summary>Indexes every source citation in a document, so a source can name all that cites it.</summary>
internal static class CitationIndex
{
    public static ILookup<string, GedCitingStructure> Build(GedDocument doc) =>
        doc.Records
            .Where(record => record.Xref is not null)
            .SelectMany(record => record.Children.SelectMany(child => SourcesIn(child)
                .Select(source => (Source: source, Site: new GedCitingStructure(record.Xref!, record.Tag, child.Tag)))))
            .Distinct()
            .ToLookup(c => c.Source, c => c.Site, StringComparer.Ordinal);

    static IEnumerable<string> SourcesIn(GedRecord node)
    {
        if (node.Tag == "SOUR" && node.IsPointerValue) yield return node.Value;
        foreach (var source in node.Children.SelectMany(SourcesIn)) yield return source;
    }
}
