namespace GedCore.Apply;

/// <summary>
/// The tree before a run, with what each merged duplicate held already on its survivor, so nothing a merge
/// carries over counts as newly written.
/// </summary>
internal static class MergedBaseline
{
    public static void Fold(GedDocument before, IReadOnlyList<(string Survivor, string Duplicate)> merges)
    {
        foreach (var (survivorXref, duplicateXref) in merges)
        {
            if (!before.ByXref.TryGetValue(survivorXref, out var survivor)
                || !before.ByXref.TryGetValue(duplicateXref, out var duplicate)) continue;
            survivor.Children.AddRange(duplicate.Children);
            foreach (var record in before.Records) Redirect(record, duplicateXref, survivorXref);
            before.MutableRecords.Remove(duplicate);
            before.RebuildXrefIndex();
        }
    }

    static void Redirect(GedRecord node, string from, string to)
    {
        foreach (var child in node.Children)
        {
            if (child.Value == from) child.SetValue(to);
            Redirect(child, from, to);
        }
    }
}
