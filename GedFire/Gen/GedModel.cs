using System.Text;
using GedCore;

namespace GedFire.Gen;

// ---------------------------------------------------------------------------
// Genealogy model — version-agnostic, built from a parsed GedDocument.
// Mirrors the VB GedParser object graph used by the original Gedfire.
// ---------------------------------------------------------------------------

public sealed class GedSourceRecord
{
    public string Xref        { get; init; } = "";
    public string Author      { get; set; } = "";
    public string Title       { get; set; } = "";
    public string Publication { get; set; } = "";
    public string Abbreviation { get; set; } = "";
    // Raw NOTE FullValue() from the GEDCOM — contains embedded pipe-delimited
    // properties (SHORTCITATION, NOCITATION, INLINE) that each inline ref
    // extracts when it resolves the pointer.
    public string NoteRaw     { get; set; } = "";
}

// One inline "2 SOUR @Sxxx@" reference, resolved against its global source.
public sealed class GedSourceRef
{
    public GedSourceRecord? GlobalSource  { get; set; }
    // The SOUR pointer as held, which names the source even when no such record resolves; "" for a note with no citation.
    public string SourceXref { get; set; } = "";
    // Fields copied from the global source (and further parsed):
    public string Author      { get; set; } = "";
    public string Title       { get; set; } = "";
    public string Publication { get; set; } = "";
    public string Note        { get; set; } = "";  // note AFTER ParseSourceNote
    public string ShortCitation { get; set; } = "";
    // The source's ABBR, which outranks a short citation held in a note.
    public string Abbreviation { get; set; } = "";
    public bool   IsNote  { get; set; }
    public bool   NoCitation    { get; set; }
    // From the inline reference itself:
    public string Page     { get; set; } = "";
    // The web address of the media object the citation links to; "" when it links none.
    public string Url      { get; set; } = "";
    public string UrlTitle { get; set; } = "";
    public string DataText { get; set; } = "";  // 3 DATA / 4 TEXT, after ParsePropertyList
    // The text DataText was read from, exactly as held: the DATA.TEXT with its markers, or a name note's own text.
    public string HeldText { get; set; } = "";
    public int?   Quay     { get; set; }        // 3 QUAY, 0-3; null when absent or out of range
    // A NOTE under NAME, or a citation of one: the note's prose, not a citation's own text, is in DataText.
    public bool   OnNameNote { get; set; }
    // 3 NOTE: the author's commentary, printed after the source in the footnote.
    public string Commentary { get; set; } = "";
    // SOUR @VOID@: no source is cited, only Commentary; never evidence.
    public bool   CommentaryOnly { get; set; }
}

/// <summary>One person-level biographical note, with any citations attached to that prose.</summary>
public sealed class GedNarrativeNote
{
    public string Text { get; set; } = "";
    // No MIME tag is GEDCOM's conventional text/plain default.
    public string? Mime { get; set; }
    public List<GedSourceRef> Sources { get; } = [];
}

/// <summary>
/// One paragraph a person's name contributes to their biography, with every citation footnoted on it. The first of
/// <see cref="Sources"/> carries the prose and says where it is held: a note under the name, or a citation's own text.
/// </summary>
public sealed record GedNameNote(string Text, IReadOnlyList<GedSourceRef> Sources)
{
    public GedSourceRef Holder => Sources[0];
}

// One displayable substructure of a fact (TYPE, AGE, CAUS, AGNC, RELI, ADDR, NOTE), or a
// family event's partner age (Tag HUSB or WIFE, Value the age).
public sealed record GedEventDetail(string Tag, string Value);

public sealed class GedEvent
{
    public string            Tag     { get; init; } = "";
    // The fact's payload: an attribute's description (OCCU "Miller") or an EVEN's; "" for an event's "Y".
    public string            Value   { get; set; } = "";
    public string            Date    { get; set; } = "";   // raw GEDCOM date string
    public string            Place   { get; set; } = "";
    public List<GedEventDetail> Details { get; } = [];
    public List<GedSourceRef> Sources { get; } = [];
    public List<GedMediaLink> Media   { get; } = [];

    public string? DetailOf(string tag) => Details.FirstOrDefault(d => d.Tag == tag)?.Value;
}

// One file within a media object (a record may carry several, e.g. multiple
// scans of the same document). Path is the raw FILE payload — a URL or a
// percent-escaped relative path.
public sealed record GedMediaFile(string Path, string MediaType, string? Medium, string? Title)
{
    public bool IsImage => MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);

    public bool IsPortrait => IsImage && string.Equals(Medium, MediaMedium.Portrait, StringComparison.OrdinalIgnoreCase);
}

// A record-level multimedia object ("0 @M1@ OBJE"), addressed by pointer from
// INDI/FAM/event OBJE links.
public sealed class GedMediaObject
{
    public string Xref { get; init; } = "";
    public List<GedMediaFile> Files { get; } = [];
    public string? Title { get; set; }        // record-level TITL

    /// <summary>The image marked as a portrait, or null when the object is not one.</summary>
    public GedMediaFile? PortraitFile => Files.FirstOrDefault(f => f.IsPortrait);
}

// A CROP region (pixels of the source image); any/all sides may be absent.
public sealed record GedCrop(int? Top, int? Left, int? Height, int? Width);

// One "OBJE @M…@" link from an INDI/FAM/event to a media object. Title
// overrides the target's own title for display; Crop is link-specific.
public sealed record GedMediaLink(GedMediaObject Target, string? Title, GedCrop? Crop)
{
    // The title to display for this link: the link's own override, else the
    // target record's TITL, else the first file's TITL.
    public string? DisplayTitle => Title ?? Target.Title ?? Target.Files.FirstOrDefault()?.Title;
}


// A name after the preferred one, such as an AKA or a married name.
public sealed record GedAlternateName(string Value, string? Type)
{
    public List<GedSourceRef> Sources { get; } = [];
    public List<GedNarrativeNote> Notes { get; } = [];
}

/// <summary>A level-1 structure of a record that cites a source, at whatever depth the citation sits.</summary>
public sealed record GedCitingStructure(string Xref, string RecordTag, string Tag);

public sealed class GedIndividual
{
    public const string UnknownString = "____";

    public string Xref        { get; init; } = "";
    public string FirstName   { get; set; } = "";
    public string MiddleName  { get; set; } = "";
    public string LastNameRaw { get; set; } = "";
    public string Title       { get; set; } = "";
    public bool   IsMale      { get; set; }
    // Whether SEX records M or F. With X, U, any other value, or no SEX at
    // all, IsMale is false and says nothing, so a caller that needs
    // "recorded female" must check this first.
    public bool   SexRecorded { get; set; }
    // The sex as recorded when GEDCOM gives it a definite meaning: M, F, or X
    // (not only male or only female). Null for U (cannot be determined),
    // any other value, or no SEX at all.
    public string? Sex        { get; set; }
    public string Fullname    { get; set; } = "";
    // Person-level NOTE/SNOTE structures in GEDCOM document order. GEDCOM
    // does not give a note a structured date, so source order is the reliable
    // authored order for a multi-part biography.
    public List<GedNarrativeNote> NarrativeNotes { get; } = [];
    // Raw normalized RESN payload (e.g. "CONFIDENTIAL, LOCKED"), or null if absent.
    public string? Restriction { get; set; }

    public GedEvent? Birth   { get; set; }
    public GedEvent? Death   { get; set; }
    public GedEvent? Will    { get; set; }
    public GedEvent? Probate { get; set; }
    // The first NMR (number of marriages) whose count is 0: the recorded answer that the person never married.
    public GedEvent? NeverMarried { get; set; }
    public List<GedEvent>     Census     { get; } = [];
    // Dated events outside the fields above (burial, baptism, ..., and any family
    // event misplaced on the person), in document order; GedEvent.Tag says which.
    public List<GedEvent>     OtherEvents { get; } = [];
    // Individual attributes (OCCU, EDUC, TITL, a nonzero NMR, …) in document order.
    public List<GedEvent>     Attributes  { get; } = [];
    public List<GedSourceRef> NameSources { get; } = [];
    // What the record tools show beyond what the pages print: every fact in document order (the same
    // instances as the fields above), the other names, and the citations on the record itself.
    public List<GedEvent> Facts { get; } = [];
    public List<GedAlternateName> OtherNames { get; } = [];
    public List<GedSourceRef> Sources { get; } = [];
    // The first NAME payload when the record holds more than one, so an edit can say which it means.
    public string? PrimaryNameAmongSeveral { get; set; }

    /// <summary>
    /// The paragraphs the name contributes to the biography, in order: each "note" name source that carries prose (a
    /// note under the name, inline citation text, or a personal-note citation), with the text-less note sources that
    /// follow it as further footnotes.
    /// </summary>
    public IReadOnlyList<GedNameNote> NameNotes()
    {
        var notes = new List<GedNameNote>();
        List<GedSourceRef>? current = null;
        foreach (var sref in NameSources)
        {
            if (!sref.IsNote) { current = null; continue; }
            string text = sref.DataText.Trim();
            if (text.Length > 0)
            {
                current = [sref];
                notes.Add(new GedNameNote(text, current));
            }
            else current?.Add(sref);
        }
        return notes;
    }

    public GedFamily?       FamChild  { get; set; }
    public List<GedFamily>  FamSpouse { get; } = [];

    /// <summary>Every family as a partner, by marriage date with undated ones last; the file's FAMS order plays no part.</summary>
    public IReadOnlyList<GedFamily> FamiliesByMarriage() =>
        [.. FamSpouse.OrderBy(f => GedDate.SortKey(f.Marriage?.Date)).ThenBy(f => f.Xref, StringComparer.Ordinal)];

    /// <summary>The marriages with a spouse, in the order they are numbered.</summary>
    public IReadOnlyList<GedFamily> Marriages() => [.. FamiliesByMarriage().Where(f => f.SpouseOf(this) != null)];

    // OBJE links in document order. The first whose object holds an image
    // marked MEDI _PORTRAIT is this person's portrait; the rest print with
    // their biography.
    public List<GedMediaLink> Media { get; } = [];

    public GedMediaLink? Portrait => Media.FirstOrDefault(l => l.Target.PortraitFile is not null);

    /// <summary>The media that print with this person's biography: every link but the portrait.</summary>
    public IEnumerable<GedMediaLink> BiographyMedia
    {
        get
        {
            var portrait = Portrait;
            return Media.Where(l => !ReferenceEquals(l, portrait));
        }
    }

    // -----------------------------------------------------------------------
    // Computed display properties (mirror VB Individual members)
    // -----------------------------------------------------------------------

    public bool SurnameUnknown => GedCore.Matching.UnknownName.IsPlaceholder(GedCore.Matching.PersonNameNormalizer.Normalize(LastNameRaw));

    public string LastName =>
        string.Equals(LastNameRaw, "unknown", StringComparison.OrdinalIgnoreCase)
            ? UnknownString : LastNameRaw;

    public string FirstMiddle()
    {
        string s = FirstName;
        if (MiddleName.Length > 0) s += " " + MiddleName;
        return string.Equals(s, "unknown", StringComparison.OrdinalIgnoreCase)
            ? UnknownString : s;
    }

    public string Husbandname()
    {
        string s = FirstMiddle() + " " + LastName;
        return Title.Length > 0 ? Title + " " + s : s;
    }

    // Returns the display name as wife, factoring in previous marriages.
    // husband == null means no specific husband context (plain name).
    public string Wifename(GedIndividual? husband)
    {
        if (IsMale) return "";
        string fm = FirstMiddle();
        string ln = LastName;

        foreach (var fam in FamiliesByMarriage())
        {
            var other = fam.SpouseOf(this);
            if (other == husband) break;
            if (ln.Length > 0) fm = fm + " (" + ln + ")";
            ln = other?.LastName ?? "";
        }
        string s = fm + " " + ln;
        return Title.Length > 0 ? Title + " " + s : s;
    }

    public bool IsChildless() => FamSpouse.All(f => f.Children.Count == 0);

    public GedEvent? Burial => OtherEvents.FirstOrDefault(e => e.Tag == "BURI");

    /// <summary>The death, or when none is recorded the burial, which proves one.</summary>
    public GedEvent? DeathOrBurial => Death ?? Burial;

    public IEnumerable<GedEvent> GetEvents()
    {
        if (Birth != null) yield return Birth;
        foreach (var c in Census.OrderBy(e => GedDate.ParseYear(e.Date)))
            yield return c;
        if (Death != null) yield return Death;
        if (Burial != null) yield return Burial;
        if (Will != null) yield return Will;
        if (Probate != null) yield return Probate;
    }
}

public sealed class GedFamily
{
    public string Xref { get; init; } = "";
    public GedIndividual? Husband  { get; set; }
    public GedIndividual? Wife     { get; set; }
    public List<GedIndividual> Children { get; } = [];
    public GedEvent? Marriage { get; set; }
    public GedEvent? Divorce { get; set; }
    // Every other family fact (ENGA, MARB, ANUL, CENS, RESI, NCHI, EVEN, …) in document order.
    public List<GedEvent> OtherEvents { get; } = [];
    // Every fact in document order, the marriage and divorce among them.
    public List<GedEvent> Facts { get; } = [];
    // Citations attached to the FAM record itself (relationship provenance),
    // as opposed to the marriage event's own; footnoted on the family page's title.
    public List<GedSourceRef> Sources { get; } = [];
    public List<GedMediaLink> Media { get; } = [];

    // FAM-level NOTE/SNOTE structures in document order; research remarks often live here.
    public List<GedNarrativeNote> NarrativeNotes { get; } = [];

    public GedIndividual? SpouseOf(GedIndividual x)
    {
        if (x == Husband) return Wife;
        if (x == Wife) return Husband;
        return null;
    }
}

public sealed class GedModel
{
    public Dictionary<string, GedIndividual>  Individuals { get; } = new();
    public Dictionary<string, GedFamily>      Families    { get; } = new();
    public Dictionary<string, GedSourceRecord> Sources    { get; } = new();
    public Dictionary<string, GedMediaObject>  Media      { get; } = new();
    /// <summary>The level-0 records the model was built from, by xref.</summary>
    public IReadOnlyDictionary<string, GedRecord> Records { get; internal set; } = new Dictionary<string, GedRecord>();
    // Keyed by source xref.
    public ILookup<string, GedCitingStructure> CitingStructures { get; internal set; } =
        Array.Empty<GedCitingStructure>().ToLookup(c => c.Xref);
    // GedcomFamilies preserves GEDCOM record order — used for URL assignment so
    // the first child-producing marriage for a husband gets the shorter URL,
    // matching the original Gedfire VB behavior (VB Collection iterates in add order).
    public List<GedFamily> GedcomFamilies { get; } = [];
    // Sorted by LastName, FirstMiddle, Birth for the index:
    public List<GedIndividual> SortedIndividuals { get; internal set; } = [];
}

// GedDate/GedDateValue/GedDateKind live in GedCore; see GedCore/GedDate.cs.
// GedIndividual.GetEvents() above uses GedDate.ParseYear via the
// "using GedCore;" at the top of this file.
