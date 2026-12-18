using System.Text.Json;
using GedCore.Drafting;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The finding files validate_finding checks together. A note or fact may cite
// any other finding of the batch, or a finding staged beside the citing file,
// <id>.json, so a write-time check passes before the batch exists.
// ---------------------------------------------------------------------------

public sealed class FindingBatch
{
    public IReadOnlyList<FindingFile> Files { get; }

    /// <summary>Every draft a note or fact of the batch may cite.</summary>
    public IReadOnlyList<DraftFinding> Citable { get; }

    /// <summary>The record of each finding the batch reads that holds one, the staged files beside it included, by finding id.</summary>
    public IReadOnlyDictionary<string, JsonElement> Records { get; }

    FindingBatch(IReadOnlyList<FindingFile> files, IReadOnlyList<FindingFile> staged)
    {
        Files = files;
        Citable = [.. files.Concat(staged).Select(f => f.Draft).OfType<DraftFinding>()];
        var records = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var file in files.Concat(staged))
            if (file.Draft is { } draft && file.Record is { } record) records.TryAdd(draft.Id, record);
        Records = records;
    }

    /// <summary>Reads the files at <paramref name="fullPaths"/>, resolved by <paramref name="paths"/>, in order.</summary>
    public static FindingBatch Read(IEnumerable<string> fullPaths, ToolPaths paths) =>
        Of([.. fullPaths.Select(FindingFileReader.ReadPath)], paths);

    /// <summary>The files, with the findings staged beside them inside <paramref name="paths"/>.</summary>
    public static FindingBatch Of(IReadOnlyList<FindingFile> files, ToolPaths paths) =>
        new(files, StagedFindings.FilesCitedBeside(files.Where(f => f.Draft is not null).Select(f => (f.Name, f.Draft!)), paths));
}
