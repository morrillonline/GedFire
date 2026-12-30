namespace GedCore.Apply;

/// <summary>A note as a structure holds it: the link, and the node with the text, which for a pointer is the shared note.</summary>
internal sealed record HeldNote(GedRecord Link, GedRecord Content)
{
    public bool IsShared => !ReferenceEquals(Link, Content);

    /// <summary>The notes of the parents, those written in place before the shared ones.</summary>
    public static IEnumerable<HeldNote> Under(IEnumerable<GedRecord> parents, Func<string, GedRecord?> recordOf) =>
        parents.SelectMany(p => p.Children)
            .Where(c => c.Tag is "NOTE" or "SNOTE")
            .Select(link => link.IsPointerValue
                ? SharedNotes.TextOf(recordOf, link) is null ? null : new HeldNote(link, recordOf(link.Value)!)
                : new HeldNote(link, link))
            .OfType<HeldNote>()
            .OrderBy(n => n.IsShared);
}
