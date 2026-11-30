namespace GedCore.Apply;

/// <summary>Removes every pointer to a record that is being deleted, wherever in the document it sits.</summary>
internal static class PointerSweep
{
    /// <summary>Removes each structure whose payload is <paramref name="xref"/>; returns, per level-0 record, how many it removed.</summary>
    public static IReadOnlyDictionary<GedRecord, int> Remove(ApplyState state, string xref)
    {
        var removedFrom = new Dictionary<GedRecord, int>();
        foreach (var root in state.Doc.Records)
        {
            int removed = RemoveBelow(root, xref);
            if (removed == 0) continue;
            removedFrom[root] = removed;
            state.Mutated();
            state.Touch(root);
        }
        return removedFrom;
    }

    private static int RemoveBelow(GedRecord node, string xref)
    {
        int removed = node.Children.RemoveAll(c => c.Value == xref);
        foreach (var child in node.Children)
            removed += RemoveBelow(child, xref);
        return removed;
    }
}
