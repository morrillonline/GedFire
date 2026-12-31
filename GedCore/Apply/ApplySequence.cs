using GedCore.Ged70;

namespace GedCore.Apply;

/// <summary>
/// Changesets applied in memory in order, each to the document the ones before it left, and what the whole sequence did.
/// </summary>
public sealed class ApplySequence(byte[] original)
{
    readonly List<(string Survivor, string Duplicate)> _merges = [];
    readonly HashSet<string> _touched = new(StringComparer.Ordinal);
    readonly BiographyEvidence _evidence = new();

    /// <summary>The document as the changesets applied so far leave it.</summary>
    public byte[] Document { get; private set; } = original;

    public bool Changed { get; private set; }

    /// <summary>Applies the next changeset; one that fails leaves the document as it was.</summary>
    public ApplyResult Apply(Changeset changeset, IReadOnlyCollection<int> items, CancellationToken cancellationToken = default)
    {
        var result = ChangesetApplier.Run(Document, changeset, items, dryRun: false, cancellationToken: cancellationToken);
        if (!result.Success) return result;
        if (result.OutputBytes is { } output)
        {
            Document = output;
            Changed = true;
        }
        _merges.AddRange(result.Merges);
        _touched.UnionWith(result.Changes.Touched);
        _evidence.Add(result.Evidence);
        return result;
    }

    /// <summary>What the whole sequence so far did, as one run: the original document against the current one.</summary>
    public ApplyResult SoFar()
    {
        var before = Read(original);
        MergedBaseline.Fold(before, _merges);
        var after = Read(Document);
        var touched = _touched.Where(after.ByXref.ContainsKey).Select(x => after.ByXref[x]).ToList();
        var biographies = BiographyCredit.Find(before, after, touched, _evidence.OnSurvivors(_merges));
        return new ApplyResult
        {
            Success = true, OutputBytes = Document, Before = before, After = after,
            Changes = TreeChanges.Between(before, after, touched, biographies),
        };
    }

    static GedDocument Read(byte[] bytes) => Ged70Parser.Read(new MemoryStream(bytes));
}
