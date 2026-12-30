namespace GedCore.Apply;

/// <summary>
/// Brings the citations on one structure (a fact, a note, or a FAM) in line
/// with the citations a request states, one source at a time. One source may
/// be cited on many pages of one structure, each page its own citation, and
/// on one page at several grades, each grade its own citation:
///   1. a stated citation whose page and grade equal an existing citation's
///      updates that citation's other fields, whatever text it quotes;
///   2. a stated citation whose page equals an existing citation's page of
///      that source (or that names no page, against one with none) updates
///      that citation's other fields, its grade among them;
///   3. a stated citation with <see cref="Citation.ReplacesPage"/> corrects
///      the existing citation on that page: its page and other fields are
///      rewritten; no existing citation on that page is an error, unless one
///      already holds the new page, which makes the correction a no-op repeat;
///   4. any other stated citation is added beside the existing ones.
/// A page is never changed unless the request names the page it replaces.
/// Nothing is ever removed here; removal is deleteCitation's job.
///
/// Commentary-only citations (<see cref="GedRecord.VoidPointer"/>) have no
/// page to match on: one whose commentary the structure already carries is a
/// no-op, and any other is added beside the rest.
/// </summary>
internal static class CitationReconciler
{
    public static List<string> Upsert(ApplyState state, GedRecord structure, IReadOnlyList<Citation> citations, string context)
    {
        var changes = new List<string>();
        foreach (var commentary in citations.Where(c => c.IsCommentaryOnly))
            if (CommentaryCitation(structure, commentary.Commentary!) is null)
                changes.Add(NodeBuilder.AddCitation(state, structure, commentary));
        foreach (var group in citations.Where(c => !c.IsCommentaryOnly).GroupBy(c => c.Source))
        {
            var swapped = group.Select(c => c.SwappedFrom).OfType<string>().ToHashSet(StringComparer.Ordinal);
            var existing = Resolve.CitationsOnStructure(structure, group.Key, swapped);
            foreach (var (node, citation) in Plan(context, group.Key, existing, [.. group]))
            {
                string? change = node is null
                    ? NodeBuilder.AddCitation(state, structure, citation)
                    : NodeBuilder.UpdateCitation(state, structure, node, citation);
                if (change is not null) changes.Add(change);
            }
        }
        return changes;
    }

    static List<(GedRecord? Node, Citation Citation)> Plan(string context, string source, IReadOnlyList<GedRecord> existing, IReadOnlyList<Citation> stated)
    {
        var unmatched = existing.ToList();
        var matches = new GedRecord?[stated.Count];
        // A held citation of the same page and grade is taken first, so a page cited at two grades keeps both.
        for (int i = 0; i < stated.Count; i++)
            if (stated[i] is { ReplacesPage: null, Quay: { } quay } citation)
                matches[i] = Take(unmatched, node => SamePage(node, citation) && QuayOf(node) == quay, quay);
        for (int i = 0; i < stated.Count; i++)
        {
            var citation = stated[i];
            if (matches[i] is not null) continue;
            matches[i] = citation.ReplacesPage is { } replaced
                ? Take(unmatched, node => (PageOf(node) ?? "") == replaced, citation.Quay)
                  ?? Take(unmatched, node => PageOf(node) == citation.Page, citation.Quay)
                  ?? throw new InvalidOperationException(
                      $"{context}: citation {source}: replacesPage \"{replaced}\" names no citation of {source} on the structure " +
                      $"(pages: {DescribePages(existing)})")
                : Take(unmatched, node => SamePage(node, citation), citation.Quay);
            if (citation.Remove.Count > 0 && matches[i] is null)
                matches[i] = TakeAlreadyRemoved(unmatched, citation) ?? throw new InvalidOperationException(
                    $"{context}: citation {source}: \"remove\" names no held citation (pages: {DescribePages(existing)})");
        }
        return [.. matches.Zip(stated)];
    }

    // The first held citation that fits, preferring one of the stated grade.
    static GedRecord? Take(List<GedRecord> unmatched, Func<GedRecord, bool> fits, int? quay)
    {
        var node = unmatched.Where(fits).OrderBy(n => QuayOf(n) == quay ? 0 : 1).FirstOrDefault();
        if (node is not null) unmatched.Remove(node);
        return node;
    }

    // A repeated removal of the page finds the citation with none.
    static GedRecord? TakeAlreadyRemoved(List<GedRecord> unmatched, Citation citation) =>
        citation.Remove.Contains("page") ? Take(unmatched, node => PageOf(node) is null, citation.Quay) : null;

    internal static int? QuayOf(GedRecord node) => int.TryParse(node.FirstChild("QUAY")?.Value, out int quay) ? quay : null;

    static bool SamePage(GedRecord node, Citation citation) =>
        citation.Page is null ? PageOf(node) is null : PageOf(node) == citation.Page;

    /// <summary>The structure's commentary-only citation whose commentary reads <paramref name="commentary"/>, or null.</summary>
    internal static GedRecord? CommentaryCitation(GedRecord structure, string commentary)
    {
        string text = NodeBuilder.NormalizeText(commentary);
        return structure.ChildrenByTag("SOUR")
            .FirstOrDefault(s => s.IsVoidPointer && s.FirstChild("NOTE")?.FullValue() == text);
    }

    static string? PageOf(GedRecord node) => node.FirstChild("PAGE")?.Value;

    internal static string DescribePages(IEnumerable<GedRecord> nodes) =>
        string.Join(", ", nodes.Select(n => PageOf(n) is string p ? $"\"{p}\"" : "no page"));
}
