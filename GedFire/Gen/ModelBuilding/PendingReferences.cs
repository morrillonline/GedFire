using GedCore;

namespace GedFire.Gen.ModelBuilding;

/// <summary>
/// The xrefs and links collected while records are created (pass 1) for <see cref="PointerResolver"/> to
/// resolve (pass 2), so the domain objects carry only resolved object-graph references. One instance serves
/// one build, so concurrent or sequential builds never interfere.
/// </summary>
internal sealed class PendingReferences
{
    /// <summary>A link to a media object by xref, with the link's own title and crop. The target OBJE may appear later in the file.</summary>
    public readonly record struct MediaLink(string Xref, string? Title, GedCrop? Crop);

    public Dictionary<GedSourceRef, string> SourceXrefs { get; } = new();
    public Dictionary<GedSourceRef, List<string>> CitationMedia { get; } = new();

    public Dictionary<GedIndividual, string> ParentFamilyXrefs { get; } = new();
    public Dictionary<GedIndividual, List<string>> SpouseFamilyXrefs { get; } = new();

    public Dictionary<GedFamily, string> HusbandXrefs { get; } = new();
    public Dictionary<GedFamily, string> WifeXrefs { get; } = new();
    public Dictionary<GedFamily, List<string>> ChildXrefs { get; } = new();

    /// <summary>Texts of level-0 NOTE (5.5) / SNOTE (7.0) records.</summary>
    public Dictionary<string, GedNarrativeNote> SharedNotes { get; } = new();

    /// <summary>Notes that are a pointer to a shared note, with that note's xref.</summary>
    public Dictionary<GedNarrativeNote, string> NotePointers { get; } = new();

    public Dictionary<GedIndividual, List<MediaLink>> IndividualMedia { get; } = new();
    public Dictionary<GedFamily, List<MediaLink>> FamilyMedia { get; } = new();
    public Dictionary<GedEvent, List<MediaLink>> EventMedia { get; } = new();
}
