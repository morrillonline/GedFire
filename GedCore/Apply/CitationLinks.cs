namespace GedCore.Apply;

/// <summary>The media objects whose file is a web address, which a citation links to for the item it was read from.</summary>
internal static class CitationLinks
{
    private const string WebPageType = "text/html";

    /// <summary>The media object of the address, created when the file holds none, with the title given.</summary>
    public static string Ensure(ApplyState state, string url, string? title)
    {
        var media = state.Doc.Records.FirstOrDefault(r => r.Tag == "OBJE" && FileOf(r, url) is not null);
        if (media is null)
        {
            var minted = XrefMinter.MintNext(state.Doc.Records.Where(r => r.Tag == "OBJE").Select(r => r.Xref ?? ""), "M");
            media = new GedRecord(0, minted, "OBJE", "");
            var file = NodeBuilder.NewNode(1, "FILE", url);
            NodeBuilder.Attach(file, NodeBuilder.NewNode(2, "FORM", WebPageType));
            NodeBuilder.Attach(media, file);
            state.AddRecord("OBJE", media);
            state.CitationLinkCandidates.Add(minted);
        }
        if (title is not null) Retitle(state, media, FileOf(media, url)!, title);
        return media.Xref!;
    }

    /// <summary>
    /// Makes <paramref name="linked"/> the one web address the citation links, or with null unlinks it; links to other
    /// media stay. True when the citation changed.
    /// </summary>
    public static bool Relink(GedDocument doc, GedRecord citation, string? linked)
    {
        var stale = citation.ChildrenByTag("OBJE").Where(l => l.Value != linked && IsWebMedia(doc, l.Value)).ToList();
        foreach (var link in stale) citation.Children.Remove(link);

        if (linked is null || citation.ChildrenByTag("OBJE").Any(l => l.Value == linked)) return stale.Count > 0;
        NodeBuilder.Attach(citation, NodeBuilder.NewNode(citation.Level + 1, "OBJE", linked));
        return true;
    }

    /// <summary>The web media objects a citation of the document links.</summary>
    public static IEnumerable<string> Cited(GedDocument doc) => doc.Records
        .SelectMany(Descendants)
        .Where(n => n.Tag == "SOUR" && n.Level > 0)
        .SelectMany(n => n.ChildrenByTag("OBJE"))
        .Select(l => l.Value)
        .Where(xref => IsWebMedia(doc, xref));

    public static void DeleteUnused(ApplyState state, List<string> log)
    {
        // One pass over the tree: there can be thousands of candidates.
        var linked = state.Doc.Records.SelectMany(Descendants)
            .Where(n => n.Tag == "OBJE" && n.Level > 0)
            .Select(n => n.Value)
            .ToHashSet(StringComparer.Ordinal);
        foreach (string xref in state.CitationLinkCandidates.Where(x => !linked.Contains(x)))
        {
            if (state.Doc.ByXref.GetValueOrDefault(xref) is not { Tag: "OBJE" } media) continue;
            state.RemoveRecord(media);
            log.Add($"media object {xref} deleted: no citation links it now");
        }
    }

    private static bool IsWebMedia(GedDocument doc, string xref) =>
        doc.ByXref.GetValueOrDefault(xref) is { Tag: "OBJE" } media && media.ChildrenByTag("FILE").Any(f => WebAddress.Is(f.Value));

    private static GedRecord? FileOf(GedRecord media, string url) => media.ChildrenByTag("FILE").FirstOrDefault(f => f.Value == url);

    private static void Retitle(ApplyState state, GedRecord media, GedRecord file, string title)
    {
        var held = file.FirstChild("TITL");
        if ((held?.Value ?? "") == title) return;
        state.RetitledLinks[file.Value] = $"title of {file.Value} '{held?.Value}' → '{title}', for every citation of it";
        if (title.Length == 0) file.Children.Remove(held!);
        else if (held is null) NodeBuilder.Attach(file, NodeBuilder.NewNode(2, "TITL", title));
        else held.SetValue(title);
        state.Mutated();
        state.Touch(media);
    }

    private static IEnumerable<GedRecord> Descendants(GedRecord node) =>
        node.Children.SelectMany(Descendants).Prepend(node);
}
