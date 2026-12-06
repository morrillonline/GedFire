using System.Text.RegularExpressions;

namespace GedCore.Validate.Evidence;

/// <summary>
/// The policy keys the evidence checks read. <see cref="CollectionSourceTitles"/> (sourceTitleScope "collection") refuses
/// a new source titled for one record; <see cref="NoteEventWords"/> maps a tag to the words a note uses for it;
/// <see cref="RequireDate"/> names tags, beyond CENS and RESI, that a written fact must date.
/// </summary>
public sealed record EvidenceOptions
{
    public static readonly EvidenceOptions None = new();

    public bool CollectionSourceTitles { get; init; }
    public IReadOnlyDictionary<string, Regex> NoteEventWords { get; init; } = new Dictionary<string, Regex>();
    public IReadOnlyList<string> RequireDate { get; init; } = [];
}
