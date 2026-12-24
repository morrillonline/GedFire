namespace GedCore.Apply;

/// <summary>Judges the pages a run writes; a source's page the tree already held is left alone.</summary>
internal static class WrittenPages
{
    public static IEnumerable<string> Faults(GedDocument before, GedDocument after, IEnumerable<GedRecord> touched)
    {
        var held = before.Records.SelectMany(Pages).ToHashSet();
        foreach (var (source, page) in touched.SelectMany(Pages).Distinct().Where(p => !held.Contains(p)))
        {
            if (!after.ByXref.TryGetValue(source, out var record)) continue;
            if (RepeatedSourceInPage.Fault(page, record.FirstChild("TITL")?.Value, record.FirstChild("AUTH")?.Value) is { } fault)
                yield return $"citation of {source}: page \"{page}\" {fault}";
        }
    }

    static IEnumerable<(string Source, string Page)> Pages(GedRecord node)
    {
        if (node.Tag == "SOUR" && node.Level > 0 && node.FirstChild("PAGE")?.Value is { } page) yield return (node.Value!, page);
        foreach (var child in node.Children)
            foreach (var cited in Pages(child))
                yield return cited;
    }
}
