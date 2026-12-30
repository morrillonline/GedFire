using GedCore;
using GedCore.Apply;
using GedFire.Gen;
using GedFire.Gen.ModelBuilding;
using GedFire.Match;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// Maps one xref in a GedModel to the record shape get_record and get_records
// return: person, family, source, or not_found. Pure mapping with no matching
// or scoring logic; media paths resolve against the directory it is built with.
// ---------------------------------------------------------------------------

public sealed class RecordMapper
{
    readonly string _mediaDir;

    public RecordMapper(string mediaDir)
    {
        if (string.IsNullOrEmpty(mediaDir)) throw new ArgumentException("Media directory must not be empty.", nameof(mediaDir));
        _mediaDir = mediaDir;
    }

    /// <summary>
    /// The record for one xref. A source looked up directly carries CitedBy;
    /// a person or family carries the full text of every source it cites when
    /// <paramref name="includeSources"/> is set.
    /// </summary>
    public object Map(GedModel model, string xref, bool includeSources = false)
    {
        if (model.Individuals.TryGetValue(xref, out var indi))
        {
            var person = MapPerson(indi);
            return includeSources ? person with { Sources = SourcesCitedBy(model, [person]) } : person;
        }
        if (model.Families.TryGetValue(xref, out var fam))
        {
            var family = MapFamily(fam);
            return includeSources ? family with { Sources = SourcesCitedBy(model, [family]) } : family;
        }
        if (model.Sources.TryGetValue(xref, out var src))
            return MapSource(src) with { CitedBy = CitedBy(model, xref) };
        return new NotFoundRecord("not_found", xref);
    }

    /// <summary>A person or family record with the handle of each fact, citation and note it holds; others unchanged.</summary>
    public static object WithHandles(object record, GedModel model) => record switch
    {
        PersonRecord p => p with { Handles = Handles.Of(model.Records[p.Xref]) },
        FamilyRecord f => f with { Handles = Handles.Of(model.Records[f.Xref]) },
        _ => record,
    };

    /// <summary>Each source cited anywhere on the given person and family records, once, in first-cited order.</summary>
    public IReadOnlyList<SourceRecord> SourcesCitedBy(GedModel model, IEnumerable<object> records) =>
        [.. records.SelectMany(CitationsOn)
            .Select(c => c.Source)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .Where(model.Sources.ContainsKey)
            .Select(xref => MapSource(model.Sources[xref]))];

    static IEnumerable<CitationDetail> CitationsOn(object record) => record switch
    {
        PersonRecord p => p.NameCitations
            .Concat((p.OtherNames ?? []).SelectMany(n => n.Citations.Concat(n.Notes.SelectMany(note => note.Citations))))
            .Concat(EventCitations(p.Birth)).Concat(EventCitations(p.Death))
            .Concat(EventCitations(p.Will)).Concat(EventCitations(p.Probate))
            .Concat(p.Census.SelectMany(EventCitations))
            .Concat(p.OtherEvents.SelectMany(e => e.Citations))
            .Concat(p.Notes.SelectMany(n => n.Citations))
            .Concat(p.Citations ?? [])
            .Concat(p.FamiliesAsSpouse.SelectMany(f => EventCitations(f.Marriage))),
        FamilyRecord f => EventCitations(f.Marriage)
            .Concat(f.OtherEvents.SelectMany(e => e.Citations))
            .Concat(f.Notes.SelectMany(n => n.Citations))
            .Concat(f.Citations),
        _ => [],
    };

    static IEnumerable<CitationDetail> EventCitations(EventDetail? ev) => ev?.Citations ?? [];

    static List<CitedByEntry> CitedBy(GedModel model, string sourceXref) =>
        [.. model.CitingStructures[sourceXref].Select(c =>
            new CitedByEntry(c.Xref, RecordTypeOf(c.RecordTag), FieldOf(c), c.Tag))];

    static string RecordTypeOf(string recordTag) => recordTag switch
    {
        "INDI" => "person",
        "FAM" => "family",
        "OBJE" => "media",
        "NOTE" or "SNOTE" => "note",
        _ => "other",
    };

    static string FieldOf(GedCitingStructure site) => (site.RecordTag, site.Tag) switch
    {
        (_, "NOTE" or "SNOTE") => "note",
        ("INDI", "NAME") => "name",
        ("INDI", "BIRT") => "birth",
        ("INDI", "DEAT") => "death",
        ("INDI", "WILL") => "will",
        ("INDI", "PROB") => "probate",
        ("INDI", "CENS" or "RESI") => "census",
        ("INDI", "SOUR") => "personCitation",
        ("INDI", var tag) when IndividualParser.AttributeTags.Contains(tag) => "attribute",
        ("INDI", _) => "otherEvent",
        ("FAM", "MARR") => "marriage",
        ("FAM", "SOUR") => "familyCitation",
        ("FAM", _) => "familyEvent",
        _ => "other",
    };

    // -------------------------------------------------------------------
    // Person mapping
    // -------------------------------------------------------------------

    PersonRecord MapPerson(GedIndividual indi) => new(
        "person",
        indi.Xref,
        PersonDisplay.FullName(indi),
        OrNull(indi.Title),
        indi.Sex,
        MapEvent(indi.Birth),
        MapEvent(indi.Death),
        MapEvent(indi.Will),
        MapEvent(indi.Probate),
        [.. indi.Census.Select(ev => MapEvent(ev)!)],
        [.. indi.Facts.Where(f => !HasOwnField(indi, f)).Select(MapOtherEvent)],
        MapCitations(indi.NameSources),
        [.. indi.NarrativeNotes.Select(MapNote)],
        indi.Restriction,
        MapMediaList(indi.Media),
        MapFamilyAsChild(indi.FamChild),
        [.. indi.FamSpouse.Select(f => MapSpouseFamily(f, indi))])
    {
        ApproximateDeath = indi.Death is null && indi.Burial is { } burial ? MapEvent(burial) : null,
        OtherNames = indi.OtherNames.Count == 0 ? null : [.. indi.OtherNames.Select(MapName)],
        Citations = indi.Sources.Count == 0 ? null : MapCitations(indi.Sources),
    };

    static bool HasOwnField(GedIndividual indi, GedEvent fact) =>
        fact == indi.Birth || fact == indi.Death || fact == indi.Will || fact == indi.Probate || indi.Census.Contains(fact);

    static NameDetail MapName(GedAlternateName name) => new(
        name.Value.Replace("/", "").Trim(), name.Type, MapCitations(name.Sources), [.. name.Notes.Select(MapNote)]);

    static ParentFamilyReference? MapFamilyAsChild(GedFamily? famChild)
    {
        if (famChild is null) return null;
        return new ParentFamilyReference(
            famChild.Xref,
            famChild.Husband != null ? PersonDisplay.FullName(famChild.Husband) : null,
            famChild.Wife != null ? PersonDisplay.FullName(famChild.Wife) : null);
    }

    SpouseFamilyDetail MapSpouseFamily(GedFamily fam, GedIndividual owner)
    {
        var spouse = fam.SpouseOf(owner);
        return new SpouseFamilyDetail(
            fam.Xref,
            spouse != null ? PersonDisplay.FullName(spouse) : null,
            MapEvent(fam.Marriage),
            [.. fam.Children.Select(MapChild)]);
    }

    // -------------------------------------------------------------------
    // Family mapping
    // -------------------------------------------------------------------

    FamilyRecord MapFamily(GedFamily fam) => new(
        "family",
        fam.Xref,
        MapSpouseReference(fam.Husband),
        MapSpouseReference(fam.Wife),
        MapEvent(fam.Marriage),
        MapCitations(fam.Sources),
        [.. fam.Children.Select(MapChild)],
        MapMediaList(fam.Media),
        [.. fam.Facts.Where(f => f != fam.Marriage).Select(MapOtherEvent)],
        [.. fam.NarrativeNotes.Select(MapNote)]);

    static SpouseReference? MapSpouseReference(GedIndividual? indi) =>
        indi is null ? null : new SpouseReference(indi.Xref, PersonDisplay.FullName(indi));

    static ChildIdentity MapChild(GedIndividual child) => new(
        child.Xref,
        PersonDisplay.FullName(child),
        child.Birth is null ? null : NullIfZero(GedDate.ParseYear(child.Birth.Date)));

    // -------------------------------------------------------------------
    // Source mapping
    // -------------------------------------------------------------------

    static SourceRecord MapSource(GedSourceRecord src)
    {
        string note = FtmCitationText.ParseSourceNote(src.NoteRaw, out _, out _);
        return new SourceRecord(
            "source",
            src.Xref,
            OrNull(src.Author),
            OrNull(src.Title),
            OrNull(src.Publication),
            OrNull(note));
    }

    // -------------------------------------------------------------------
    // Shared: events, notes, media, citations
    // -------------------------------------------------------------------

    EventDetail? MapEvent(GedEvent? ev)
    {
        if (ev is null) return null;
        return new EventDetail(
            OrNull(ev.Date),
            NullIfZero(GedDate.ParseYear(ev.Date)),
            GedDate.Qualifier(ev.Date),
            OrNull(ev.Place),
            MapCitations(ev.Sources),
            MapMediaList(ev.Media))
        {
            Value = OrNull(ev.Value),
            Details = MapDetails(ev),
        };
    }

    OtherEventDetail MapOtherEvent(GedEvent ev) => new(
        ev.Tag,
        OrNull(ev.Date),
        NullIfZero(GedDate.ParseYear(ev.Date)),
        GedDate.Qualifier(ev.Date),
        OrNull(ev.Place),
        MapCitations(ev.Sources),
        MapMediaList(ev.Media))
    {
        Value = OrNull(ev.Value),
        Details = MapDetails(ev),
    };

    static List<FactSubstructure>? MapDetails(GedEvent ev) =>
        ev.Details.Count == 0 ? null : [.. ev.Details.Select(d => new FactSubstructure(d.Tag, d.Value))];

    static NoteDetail MapNote(GedNarrativeNote note) =>
        new(note.Text, note.Mime, MapCitations(note.Sources));

    // A citation naming a source record that does not exist is dropped; an
    // inline note, or commentary that cites no source, is kept.
    static List<CitationDetail> MapCitations(IEnumerable<GedSourceRef> sourceRefs) =>
        [.. sourceRefs
            .Where(s => s.GlobalSource != null || s.IsNote || s.CommentaryOnly)
            .Select(s => new CitationDetail(
                s.CommentaryOnly ? "commentary" : s.NoCitation ? "personalNote" : s.IsNote ? "inlineNote" : "citation",
                s.GlobalSource?.Xref,
                OrNull(s.Page),
                OrNull(s.DataText),
                s.Quay,
                OrNull(s.Commentary),
                OrNull(s.Url),
                OrNull(s.UrlTitle)))];

    List<MediaDetail> MapMediaList(IEnumerable<GedMediaLink> links) =>
        [.. links.Select(MapMedia)];

    MediaDetail MapMedia(GedMediaLink link) => new(
        link.Target.Xref,
        OrNull(link.DisplayTitle),
        MapCrop(link.Crop),
        [.. link.Target.Files.Select(MapMediaFile)]);

    // Resolves a raw GEDCOM FILE payload the same way SiteGenerator's
    // ResolveMediaSrc does for HTML generation: an absolute URL passes
    // through unchanged; a relative path becomes an
    // absolute local path when it resolves to an existing file under
    // _mediaDir without escaping it; anything else keeps the raw payload,
    // flagged unresolved rather than left looking usable.
    MediaFileDetail MapMediaFile(GedMediaFile file)
    {
        var (path, resolved) = ResolveMediaPath(file.Path);
        return new MediaFileDetail(path, file.MediaType, OrNull(file.Medium), OrNull(file.Title), resolved);
    }

    (string Path, bool Resolved) ResolveMediaPath(string rawPath)
    {
        if (MediaPaths.IsAbsoluteUrl(rawPath))
            return (rawPath, true);

        string? full = MediaPaths.ResolveWithin(_mediaDir, rawPath);

        return full is not null && File.Exists(full) ? (full, true) : (rawPath, false);
    }

    static CropDetail? MapCrop(GedCrop? crop) =>
        crop is null ? null : new CropDetail(crop.Top, crop.Left, crop.Height, crop.Width);

    static string? OrNull(string? s) => string.IsNullOrEmpty(s) ? null : s;

    static int? NullIfZero(int year) => year != 0 ? year : null;
}
