using GedCore.Validate;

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

    /// <summary>A finding the tree already had, as it reads once its duplicates' xrefs are their survivors'.</summary>
    public static GedDiagnostic OnSurvivors(GedDiagnostic finding, IReadOnlyList<(string Survivor, string Duplicate)> merges)
    {
        foreach (var (survivor, duplicate) in merges)
            finding = finding with
            {
                Xref = finding.Xref == duplicate ? survivor : finding.Xref,
                Message = finding.Message.Replace(duplicate, survivor),
                Identity = finding.Identity?.Replace(duplicate, survivor),
            };
        return finding;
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
