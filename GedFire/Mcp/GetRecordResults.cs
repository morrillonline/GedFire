using GedCore.Apply;
using System.Text.Json.Serialization;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// get_record's four result shapes, mirroring GetRecordTool.OutputSchemaJson
// property-for-property. Serialized with the shared
// CallToolResults.JsonOptions. Pure data — every mapping from a
// GedIndividual/GedFamily/GedSourceRecord to these records happens in
// GetRecordTool, not here.
// ---------------------------------------------------------------------------

public sealed record MediaFileDetail(string Path, string MediaType, string? Medium, string? Title, bool Resolved);

public sealed record CropDetail(int? Top, int? Left, int? Height, int? Width);

public sealed record MediaDetail(string Xref, string? Title, CropDetail? Crop, IReadOnlyList<MediaFileDetail> Files);

/// <summary>
/// One citation on a fact, note, or name. Kind is "citation" (a real source
/// citation), "inlineNote" (prose carried on the citation), "personalNote"
/// (the personal-note pseudo-source, which cites nothing), or "commentary"
/// (the author's comment alone, SOUR @VOID@). Source is null for an inline
/// note that names no source record, and for commentary.
/// </summary>
public sealed record CitationDetail(string Kind, string? Source, string? Page, string? DataText, int? Quay, string? Commentary = null, string? Url = null, string? UrlTitle = null);

/// <summary>One substructure of a fact, such as its TYPE, AGE, CAUS or NOTE.</summary>
public sealed record FactSubstructure(string Tag, string Value);

public sealed record EventDetail(
    string? Date,
    int? Year,
    string? Qualifier,
    string? Place,
    IReadOnlyList<CitationDetail> Citations,
    IReadOnlyList<MediaDetail> Media)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Value { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FactSubstructure>? Details { get; init; }
}

/// <summary>A fact or attribute with no field of its own, named by its GEDCOM tag (BURI, OCCU, NCHI, ...).</summary>
public sealed record OtherEventDetail(
    string Tag,
    string? Date,
    int? Year,
    string? Qualifier,
    string? Place,
    IReadOnlyList<CitationDetail> Citations,
    IReadOnlyList<MediaDetail> Media)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Value { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FactSubstructure>? Details { get; init; }
}

public sealed record NameDetail(string Name, string? Type, IReadOnlyList<CitationDetail> Citations, IReadOnlyList<NoteDetail> Notes);

public sealed record NoteDetail(string Text, string? Mime, IReadOnlyList<CitationDetail> Citations);

public sealed record ChildIdentity(string Xref, string Name, int? BirthYear);

public sealed record ParentFamilyReference(string Xref, string? FatherName, string? MotherName);

public sealed record SpouseReference(string Xref, string Name);

public sealed record SpouseFamilyDetail(
    string Xref,
    string? SpouseName,
    EventDetail? Marriage,
    IReadOnlyList<ChildIdentity> Children);

public sealed record PersonRecord(
    string RecordType,
    string Xref,
    string Name,
    string? Title,
    string? Sex,
    EventDetail? Birth,
    EventDetail? Death,
    EventDetail? Will,
    EventDetail? Probate,
    IReadOnlyList<EventDetail> Census,
    IReadOnlyList<OtherEventDetail> OtherEvents,
    IReadOnlyList<CitationDetail> NameCitations,
    IReadOnlyList<NoteDetail> Notes,
    string? Restriction,
    IReadOnlyList<MediaDetail> Media,
    ParentFamilyReference? FamilyAsChild,
    IReadOnlyList<SpouseFamilyDetail> FamiliesAsSpouse)
{
    /// <summary>Present only when get_record was asked to includeSources.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SourceRecord>? Sources { get; init; }

    /// <summary>Present only when handles were asked for.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<HeldItem>? Handles { get; init; }

    /// <summary>Present only for a person with a burial and no death: the burial, which approximates the death.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EventDetail? ApproximateDeath { get; init; }

    /// <summary>The names after the preferred one; omitted when there are none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<NameDetail>? OtherNames { get; init; }

    /// <summary>The citations on the person record itself; omitted when there are none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<CitationDetail>? Citations { get; init; }
}

public sealed record FamilyRecord(
    string RecordType,
    string Xref,
    SpouseReference? Husband,
    SpouseReference? Wife,
    EventDetail? Marriage,
    IReadOnlyList<CitationDetail> Citations,
    IReadOnlyList<ChildIdentity> Children,
    IReadOnlyList<MediaDetail> Media,
    IReadOnlyList<OtherEventDetail> OtherEvents,
    IReadOnlyList<NoteDetail> Notes)
{
    /// <summary>Present only when get_record was asked to includeSources.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SourceRecord>? Sources { get; init; }

    /// <summary>Present only when handles were asked for.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<HeldItem>? Handles { get; init; }
}

/// <summary>One structure that cites a source: its record, the record view's field for it, and its GEDCOM tag.</summary>
public sealed record CitedByEntry(string Xref, string RecordType, string Field, string Tag);

public sealed record SourceRecord(
    string RecordType,
    string Xref,
    string? Author,
    string? Title,
    string? Publication,
    string? Note)
{
    /// <summary>Present only on a direct lookup of the source, never on a source embedded by includeSources.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<CitedByEntry>? CitedBy { get; init; }
}

public sealed record NotFoundRecord(string RecordType, string Xref);
