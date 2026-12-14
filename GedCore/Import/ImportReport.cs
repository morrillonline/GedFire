namespace GedCore.Import;

/// <summary>A source person and the master person it is, or was created as.</summary>
public sealed record ImportedPerson(string Source, string Master, string Name);

/// <summary>A source person correlation could not decide, so nothing was written for it.</summary>
public sealed record AmbiguousPerson(string Source, string Name, string Reason, IReadOnlyList<ImportCandidate> Candidates);

/// <summary>A new source person left out because it hangs on an ambiguous person.</summary>
public sealed record HeldPerson(string Source, string Name, string Reason);

/// <summary>A source family: "matched" to a master family, "new", or "skipped" with the reason.</summary>
public sealed record ImportedFamily(string Source, string? Master, string Outcome, string? Reason = null);

/// <summary>One side of a conflict: the fact's value as held, and the sources cited for it.</summary>
public sealed record FactSide(string Value, IReadOnlyList<string> Citations);

/// <summary>A source fact that differs from the master's value of the same fact. The master's value stays.</summary>
public sealed record ImportConflict(string Record, string SourceRecord, string Fact, FactSide Master, FactSide Source);

/// <summary>
/// One media file the import placed: "copied" into media/ (in a dry run, would be), "reused" because the same bytes are
/// already there, "missing" from the source, or "url" left as the web address it is.
/// </summary>
public sealed record ImportedMediaFile(string Source, string? Destination, string Outcome);

/// <summary>The import's tallies.</summary>
public sealed record ImportCounts(
    int MatchedPeople, int NewPeople, int AmbiguousPeople, int HeldPeople, int ConflictingPeople,
    int MatchedFamilies, int NewFamilies, int SkippedFamilies,
    int FactsAdded, int CitationsAdded, int NotesAdded, int RelationshipsAdded,
    int MediaLinksAdded, int MediaObjectsAdded, int SourcesAdded, int FilesCopied, int FilesMissing);

/// <summary>Everything an import decided and wrote, or in a dry run would write.</summary>
public sealed class ImportReport
{
    public List<ImportedPerson> MatchedPeople { get; } = [];
    public List<ImportedPerson> NewPeople { get; } = [];
    public List<AmbiguousPerson> AmbiguousPeople { get; } = [];
    public List<HeldPerson> HeldPeople { get; } = [];
    public List<ImportedFamily> Families { get; } = [];
    public List<ImportConflict> Conflicts { get; } = [];
    public List<ImportedMediaFile> MediaFiles { get; } = [];

    internal int FactsAdded { get; set; }
    internal int CitationsAdded { get; set; }
    internal int NotesAdded { get; set; }
    internal int RelationshipsAdded { get; set; }
    internal int MediaLinksAdded { get; set; }
    internal int MediaObjectsAdded { get; set; }
    internal int SourcesAdded { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public ImportCounts Counts
    {
        get
        {
            var people = MatchedPeople.Select(p => p.Master).ToHashSet(StringComparer.Ordinal);
            return new(
                MatchedPeople.Count, NewPeople.Count, AmbiguousPeople.Count, HeldPeople.Count,
                Conflicts.Select(c => c.Record).Where(people.Contains).Distinct().Count(),
                Families.Count(f => f.Outcome == "matched"), Families.Count(f => f.Outcome == "new"), Families.Count(f => f.Outcome == "skipped"),
                FactsAdded, CitationsAdded, NotesAdded, RelationshipsAdded, MediaLinksAdded, MediaObjectsAdded, SourcesAdded,
                MediaFiles.Count(m => m.Outcome == "copied"), MediaFiles.Count(m => m.Outcome == "missing"));
        }
    }
}
