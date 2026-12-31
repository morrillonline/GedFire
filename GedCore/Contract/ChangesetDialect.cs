namespace GedCore.Contract;

/// <summary>The JSON type of one changeset field.</summary>
/// <summary>A field's JSON type. <see cref="StringOrObjectArray"/> is an array whose each entry is a string or an object of the field's shape.</summary>
public enum DialectType { String, Integer, Boolean, Object, StringArray, ObjectArray, StringOrObjectArray }

/// <summary>One field of a changeset object. An object or object array names the shape it holds.</summary>
public sealed record DialectField(string Name, DialectType Type, string Description)
{
    public bool Required { get; init; }

    /// <summary>The shape an object, or each element of an object array, holds; <see cref="ChangesetDialect.Op"/> for an op.</summary>
    public string? Shape { get; init; }

    public IReadOnlyList<string> Values { get; init; } = [];
    public string? Pattern { get; init; }
    public int? Minimum { get; init; }
    public int? Maximum { get; init; }
    public int? MinItems { get; init; }

    /// <summary>The string is written to the file as a DATE payload, so it must be a GEDCOM 7 date.</summary>
    public bool GedcomDate { get; init; }

    /// <summary>A blank string is meaningful: it removes what the field names, selects a blank value, or is never written.</summary>
    public bool MayBeBlank { get; init; }
}

/// <summary>One object of the changeset dialect: an op, or a structure an op or the envelope holds.</summary>
public sealed record DialectShape(string Name, string Description, IReadOnlyList<DialectField> Fields)
{
    public DialectField? Field(string name) => Fields.FirstOrDefault(f => f.Name == name);

    /// <summary>A shape no op writes to the file, so any of its strings may be blank.</summary>
    public DialectShape NeverWritten() => this with { Fields = [.. Fields.Select(f => f with { MayBeBlank = true })] };
}

/// <summary>
/// The changeset contract: every object a changeset holds and every field each object takes. The contract
/// checker, the published JSON Schema and describe_changeset_ops are all read from here, so they cannot drift.
/// </summary>
public static class ChangesetDialect
{
    /// <summary>The published changeset schema's version (its x-schemaVersion); changeset files do not carry it.</summary>
    public const string SchemaVersion = "4.21";

    /// <summary>The shape name an op array names: each element is the op its "op" field names.</summary>
    public const string Op = "op";

    public const string Envelope = "changeset";

    public const string XrefPattern = "^@[^@]+@$";

    static DialectField Str(string name, string description, bool required = false) =>
        new(name, DialectType.String, description) { Required = required };

    static DialectField Blankable(DialectField field) => field with { MayBeBlank = true };

    static DialectField Xref(string name, string description, bool required = false) =>
        new(name, DialectType.String, description) { Required = required, Pattern = XrefPattern };

    static DialectField Enum(string name, string description, params string[] values) =>
        new(name, DialectType.String, description) { Values = values };

    static DialectField Obj(string name, string shape, string description, bool required = false) =>
        new(name, DialectType.Object, description) { Shape = shape, Required = required };

    static DialectField Objs(string name, string shape, string description, bool required = false, int? minItems = null) =>
        new(name, DialectType.ObjectArray, description) { Shape = shape, Required = required, MinItems = minItems };

    static DialectField Strs(string name, string description) => new(name, DialectType.StringArray, description);

    static DialectField Removals(string description, params string[] values) =>
        new("remove", DialectType.StringArray, description) { Values = values, MinItems = 1 };

    static DialectField Citations(string description) =>
        Objs("citations", "citation", "Source citations, always an array; omit or leave empty for none. " + description);

    static readonly DialectField At = new("at", DialectType.String,
        "A handle from get_record with handles: true, such as \"@I1@:1a2b3c4d\". It stands for record and for whatever selects the fact, citation or note, so omit those fields.")
    { Pattern = GedCore.Apply.Handles.Pattern };

    static readonly DialectField Findings =
        Strs("findings", "The ids of the findings-table entries this op rests on, written by draft_changeset.");

    static readonly DialectField Value = Str("value",
        "The fact's text payload, a string: the name for NAME, the sex for SEX, the description for OCCU, RESI, EVEN and the other attributes. An event such as BIRT takes date and place instead, or \"Y\" alone when it is known to have happened and nothing dates or places it.");

    static readonly DialectField Date = Str("date",
        "A GEDCOM 7 date in upper case, such as \"5 MAR 1806\", \"ABT 1806\" or \"BET 1806 AND 1810\", for an event or a dated attribute; any other form is refused. A text fact such as NAME takes no date.") with { GedcomDate = true };

    static readonly DialectField Place = Str("place",
        "The place, for an event or a placed attribute. A text fact such as NAME takes no place.");

    static readonly DialectField Substructures = Objs("substructures", "substructure",
        "Extra GEDCOM substructures written under the fact, such as TYPE. A merge resolution writes them only with keep \"value\".");

    static readonly DialectField CitedFact = Str("fact",
        "The fact's GEDCOM tag. A citation op names a fact, a note (with fact when the note is under one) or recordLevel.");

    static readonly DialectField CitedNote = Blankable(Str("note",
        "A note's exact current text, to address its citations: a note of the record, or with fact one under that fact."));

    static readonly DialectField RecordLevel = new("recordLevel", DialectType.Boolean,
        "true to address the own citations of a person or family record (on a family, the relationship provenance). Not with fact or note.");

    static readonly DialectField Match = Obj("match", "factMatch",
        "Selects which same-tag fact instance this op targets when the record carries more than one. Omit when the tag occurs at most once, or to always target the sole or created instance.");

    static readonly DialectField NotDuplicateOf = Strs("notDuplicateOf",
        "Existing person xrefs already confirmed not to be the same person as a new person this op creates; overrides the high-confidence duplicate rejection, and the refusal of a new relative the tree person already has (a parent in the same role, or a spouse or child of the same name), for those xrefs only.");

    static readonly DialectField FamilyCitations = Objs("familyCitations", "citation",
        "Citations of the family record itself (the relationship's provenance), always an array. GEDCOM 7 allows a citation on FAM but not under HUSB, WIFE or CHIL.");

    static DialectField PersonRef(string name, string description) => Xref(name,
        description + " An existing person's xref, or a @New<token>@ placeholder declared in the item's people.", required: true);

    static DialectShape OpShape(string op, params DialectField[] fields) =>
        new(op, $"The {op} op.", [new(Op, DialectType.String, "The op's kind.") { Required = true, Values = [op] }, .. fields, Findings]);

    public static readonly IReadOnlyList<DialectShape> Ops =
    [
        OpShape("createOrUpdateVital",
            At,
            Xref("record", "Target person or family xref.", required: true),
            Str("fact", "The GEDCOM tag to assert. NAME and SEX take value; BIRT, DEAT, MARR, CENS and the other events take date and place; OCCU, RESI, EVEN and the other attributes take value, date and place.", required: true),
            Value, Date, Place, Match,
            Enum("mode", "\"upsert\" (default) updates a matched or sole instance or creates one; \"add\" creates a new instance unless one with the same value, date and place exists, which gains the citations instead. \"add\" forbids match.", "upsert", "add"),
            Substructures,
            Removals("Fields to take off the held fact. A field named here cannot also be given.", "value", "date", "place"),
            Citations("They cite the fact this op writes."),
            Enum("replacedCitations", "What happens to the citations already on a fact whose value this op replaces: \"keep\" (default) or \"drop\".", "keep", "drop")),
        OpShape("deleteVital",
            At,
            Xref("record", "Target person or family xref.", required: true),
            Str("fact", "The fact or attribute tag to remove, with its citations; not a link, citation, note or media tag.", required: true),
            Match),
        OpShape("createOrUpdateSpouse",
            Xref("person", "The already-known partner's xref.", required: true),
            PersonRef("spouse", "The other partner."),
            Xref("family", "An existing family's xref, or a new @New<token>@ placeholder to create one; omit only when the two already share exactly one family."),
            Obj("marriage", "marriage", "The MARR fact, with its own citations inside it."),
            Str("familyNote", "A NOTE attached to the family record."),
            FamilyCitations, NotDuplicateOf),
        OpShape("createOrUpdateChild",
            Xref("family", "An existing family's xref, or a new @New<token>@ placeholder to create one.", required: true),
            PersonRef("child", "The child."),
            Xref("husb", "The father's xref, only when family creates a new family."),
            Xref("wife", "The mother's xref, only when family creates a new family."),
            FamilyCitations, NotDuplicateOf),
        OpShape("createOrUpdateParent",
            Xref("person", "The child's xref.", required: true),
            Enum("role", "\"father\" or \"mother\".", "father", "mother") with { Required = true },
            PersonRef("parent", "The parent."),
            Xref("family", "Which of the person's parent families to update, when there is more than one; a new @New<token>@ placeholder creates one."),
            FamilyCitations, NotDuplicateOf),
        OpShape("createOrUpdatePerson",
            PersonRef("person", "The person; a new one only as the first person of a tree that holds none. Every later person is added by a spouse, child or parent op.")),
        OpShape("createOrUpdateSource",
            Xref("xref", "An existing source's xref, or a new @New<token>@ placeholder to create one.", required: true),
            Blankable(Str("auth", "Author. On an existing source an empty string removes it.")),
            Str("title", "Title; required when xref creates a new source."),
            Blankable(Str("publ", "Publication facts: place, publisher and year, such as \"Boston: Ames Press, 1890\". On an existing source an empty string removes it.")),
            Blankable(Str("abbr", "The short form later citations print, without a page, such as \"Author, Short Title\". On an existing source an empty string removes it.")),
            Blankable(Str("url", "The collection's online location, kept in the source's composed NOTE and not printed; a footnote prints the citation's url. An empty string removes it.")),
            Blankable(Str("note", "The source's whole NOTE, replacing the composed one. An empty string removes it. Not with url.")),
            new DialectField("allCitations", DialectType.Boolean, "Write auth, title, publ, abbr or note on a source several structures cite, changing all their citations, instead of copying it. Not with url.")),
        OpShape("deleteSource",
            Xref("xref", "The source's xref. Absent is a no-op. Refused while any structure still cites it: delete those citations first, so provenance is never silently lost.", required: true)),
        OpShape("createOrUpdateCitation",
            At,
            Xref("record", "The person or family xref: the fact's record, or the record whose own citations are addressed.", required: true),
            CitedFact, CitedNote, RecordLevel,
            Match,
            Citations("At least one is required.") with { Required = true, MinItems = 1 }),
        OpShape("deleteCitation",
            At,
            Xref("record", "The person or family xref: the fact's record, or the record whose own citations are addressed.", required: true),
            CitedFact, CitedNote, RecordLevel,
            Match,
            Xref("source", "The cited source's xref to remove, or @VOID@ to remove commentary named by commentary.", required: true),
            Blankable(Str("page", "Which citation to remove when the fact cites the source on several pages; required only then.")),
            new DialectField("quay", DialectType.Integer, "Which citation to remove when the structure cites the source's page at several grades; required only then.") { Minimum = 0, Maximum = 3 },
            Blankable(Str("commentary", "With source @VOID@: the exact text of the commentary to remove.")),
            Blankable(Str("text", "The citation's DATA.TEXT exactly as held, to remove the one citation of the source that holds it; it is sought across every fact the selector matches. A text two selected citations hold is refused."))),
        OpShape("deleteCitationText",
            At,
            Xref("record", "The person or family xref holding the citation.", required: true),
            CitedFact, CitedNote, RecordLevel,
            Match,
            Xref("source", "The cited source's xref.", required: true),
            Blankable(Str("page", "The citation's page; omit it to select a citation with no page.")),
            new DialectField("quay", DialectType.Integer, "The citation's QUAY; omit it to select a citation with none.") { Minimum = 0, Maximum = 3 },
            Blankable(Str("text", "The citation's current DATA.TEXT, exactly as held. Refused when it differs from the held text.", required: true))),
        OpShape("deleteCitationPagePart",
            At,
            Xref("record", "The person or family xref holding the citation.", required: true),
            CitedFact, CitedNote, RecordLevel,
            Match,
            Xref("source", "The cited source's xref.", required: true),
            Blankable(Str("page", "The citation's current page, exactly as held.", required: true)),
            new DialectField("quay", DialectType.Integer, "The citation's QUAY; omit it to select a citation with none.") { Minimum = 0, Maximum = 3 },
            Blankable(Str("part", "The text to remove from the page, its separator included. It must occur in the page exactly once, and the page must not be left blank.", required: true))),
        OpShape("createOrUpdateNote",
            At,
            Xref("record", "Target person or family xref; a person for purpose biography.", required: true),
            Str("fact", "The tag of the fact the note is under, such as NAME for a note on a person's name; omit it for a note of the record itself."),
            Match,
            new DialectField("allRecords", DialectType.Boolean, "Change a shared note held in several places, for all of them."),
            Str("text", "The note's full text. Refer to people and sources by name; text containing a record id such as @S1@ is refused.", required: true),
            Blankable(Str("note", "An existing note's exact current text, to rewrite instead of creating a new one. The rewritten note keeps its place.")),
            Str("after", "The exact text of the note this one then stands directly after: one the record holds, or one an earlier op writes. Without it a new note goes after the record's other notes."),
            Str("mime", "\"text/plain\" (default) or \"text/html\"."),
            Str("purpose", "\"biography\" to claim biography credit for the new information this note adds: a citation, or text, none of the person's notes carried. Read from the changeset only; nothing extra is written to the file."),
            Citations("They cite the note."),
            Enum("replacedCitations", "What happens to the citations already on a note this op rewrites: \"keep\" (default) or \"drop\".", "keep", "drop"),
            new DialectField("deleteUncitedSources", DialectType.Boolean, "Delete each source a dropped citation named that nothing in the file cites once every op has applied. A source uncited before the changeset is not touched.")),
        OpShape("deleteNote",
            At,
            Xref("record", "Target person or family xref.", required: true),
            Blankable(Str("note", "The note's exact current text, to remove. Its citations go with it. A note the record holds as a pointer to a shared note loses the pointer, and the shared note is deleted once nothing in the file points to it.", required: true)),
            Str("fact", "The tag of the fact that holds the note, such as NAME for a note on a person's name; omit it for a note of the record itself. Refused when two notes under the record's facts of the tag have the text."),
            new DialectField("deleteUncitedSources", DialectType.Boolean, "Delete each source the note's citations named that nothing in the file cites once every op has applied. A source uncited before the changeset is not touched.")),
        OpShape("createOrUpdateMedia",
            Xref("xref", "An existing media object's xref, or a new @New<token>@ placeholder to create one; omit to key by files instead."),
            Blankable(Str("title", "The OBJE record's own title. On an existing object an empty string removes it.")),
            Objs("files", "mediaFile", "At least one file. On an existing object, the same paths in the same order update each FILE in place (substructures the op does not name stay); any other differing list replaces the files wholesale.", required: true, minItems: 1),
            Objs("attachTo", "mediaLink", "The people and families to link the object to.")),
        OpShape("deleteMedia",
            Xref("xref", "The media object's xref. Absent is a no-op. Every link to the object is removed with it.", required: true)),
        OpShape("deleteMediaLink",
            Xref("xref", "The media object's xref. The object itself stays in the file.", required: true),
            Xref("person", "The person to unlink the media object from. Give person or family."),
            Xref("family", "The family to unlink the media object from. Give person or family.")),
        OpShape("deleteSpouse",
            Xref("person", "One partner's xref.", required: true),
            Xref("spouse", "The other partner's xref to unlink.", required: true),
            Xref("family", "Which shared family, when the two share more than one.")),
        OpShape("deleteChild",
            Xref("family", "The family's xref.", required: true),
            Xref("child", "The child's xref to unlink.", required: true)),
        OpShape("deleteParent",
            Xref("person", "The child's xref.", required: true),
            Enum("role", "\"father\" or \"mother\".", "father", "mother") with { Required = true },
            Xref("parent", "The parent's xref to unlink; when given, nothing is removed unless that person holds the role."),
            Xref("family", "Which parent family, when the person has more than one.")),
        OpShape("createOrUpdateStructure",
            Str("record", "The record written in: its xref, \"HEAD\", or with recordType a new @New<token>@ placeholder.", required: true),
            Str("recordType", "To create a record: REPO, SUBM, SNOTE or an extension tag. A record already holding the value and substructures is reused."),
            Objs("path", "pathStep", "The steps from the record down to the structure written; omit it for the record itself."),
            Blankable(Str("value", "The payload to write; a pointer is an xref. A structure already there with one match is rewritten.")),
            new DialectField("add", DialectType.Boolean, "true to add another beside those of the tag already there."),
            Objs("substructures", "substructure", "Written under a structure or record this op creates, including any GEDCOM 7 requires.")),
        OpShape("deleteStructure",
            Str("record", "The record's xref, or \"HEAD\".", required: true),
            Objs("path", "pathStep", "The steps from the record down to the structure removed with everything under it; omit it to delete the record, which nothing may point to.")),
        OpShape("deletePerson",
            Xref("person", "The person's xref. Absent is a no-op. The record and every link to it are removed, and a family left with no partners or children goes too.", required: true)),
        OpShape("deleteFamily",
            Xref("family", "The family's xref. Absent is a no-op. The record, its facts and citations, and every link to it are removed; the partners and children stay in the file.", required: true)),
        OpShape("mergePerson",
            Xref("survivor", "The xref to keep.", required: true),
            Xref("duplicate", "The xref to fold in and delete.", required: true),
            Objs("facts", "mergeFact", "How each conflicting fact is resolved."),
            Str("survivorNote", "A NOTE to leave on the survivor, which prints on its page; without it none is written. Must not contain a record id.")),
        OpShape("mergeFamily",
            Xref("survivor", "The family xref to keep.", required: true),
            Xref("duplicate", "The second record of the same couple, to fold in and delete.", required: true),
            Objs("facts", "mergeFact", "How each conflicting family fact is resolved."),
            Str("survivorNote", "A NOTE to leave on the survivor, which prints on its page; without it none is written. Must not contain a record id.")),
    ];

    public static readonly IReadOnlyList<DialectShape> Structures =
    [
        new(Envelope, "A changeset: numbered items of ops, the new sources they cite, and the findings they rest on.",
        [
            Blankable(Str("proposal", "A free-text label for the proposal.")),
            Objs("newSources", "sourceGroup", "Sources the items cite, each group keyed by the xref its ops define. A group some item cites is applied only when a selected item cites it."),
            Objs("items", "item", "The numbered items validate_changeset and apply_changeset select from.", required: true),
            Objs("findings", "finding", "The findings table draft_changeset writes: the evidence each op's findings names."),
        ]),
        new("sourceGroup", "One newSources entry.",
        [
            Xref("xref", "The source xref the group's ops define.", required: true),
            Objs("ops", Op, "The ops that write the source.", required: true),
        ]),
        new("item", "One numbered item.",
        [
            new("item", DialectType.Integer, "The item's number, which the items argument selects.") { Required = true },
            Blankable(Str("target", "A free-text label for a human reviewer; never read.")),
            Objs("people", "person", "The new people this item's ops create, each declared once and named by its placeholder xref in a spouse, child or parent field, or in createOrUpdatePerson's person."),
            Objs("ops", Op, "The item's ops, applied in order.", required: true),
        ]),
        new("person", "A new person an item creates.",
        [
            Xref("xref", "A @New<token>@ placeholder; apply mints the real xref.", required: true),
            Str("name", "The person's NAME, e.g. \"Sarah /Blake/\".", required: true),
            Enum("sex", "The person's SEX.", "M", "F", "U", "X"),
            Objs("facts", "personFact", "Facts written on the new person when it is created."),
        ]),
        new("personFact", "A fact written on a new person.",
        [
            Str("fact", "The GEDCOM tag.", required: true),
            Value, Date, Place, Substructures,
            Citations("They cite this fact."),
        ]),
        new("citation", "One source citation, or the author's commentary alone.",
        [
            Xref("source", "The cited source: an existing xref, or a @New<token>@ placeholder a newSources group defines. @VOID@ cites no source: the citation then holds only commentary, and never counts as evidence.", required: true),
            Str("page", "Where in the source, copied verbatim; not the source's author or title. A held citation of this source with the same page and grade is updated; failing that, one with the same page; any other page adds a citation beside the others."),
            Blankable(Str("replacesPage", "The page of this source's existing citation on the structure that this one corrects; its page becomes page. Without it, a page is never changed.")),
            Str("dataText", "A verbatim extract, written as the citation's DATA.TEXT. draft_changeset writes none: a drafted citation says where the record is, and the extract stays in the finding. A held citation's text is left alone when this is omitted."),
            new("quay", DialectType.Integer, "The GEDCOM QUAY assessment, 0 to 3.") { Minimum = 0, Maximum = 3 },
            Blankable(Str("url", "The web address of the item cited, not part of page. Linked as a media object and printed after the page in the full note. An empty string removes the held link.")),
            Blankable(Str("urlTitle", "The item's title or description, printed before the url in the full note only; needs url.")),
            Str("commentary", "A sentence or two of the author's own comment on what this source says, written as the citation's NOTE and printed after the source in the footnote. Required, and the only field, when source is @VOID@."),
            Removals("Fields to take off the held citation of this source that page (and quay, at several grades) selects; give the page it holds. Refused when it names no held citation.", "page", "quay", "commentary"),
            Strs("findings", "The ids of the findings this citation was drafted from, each an entry of the changeset's findings table; draft_changeset writes it on every citation it drafts from a finding. check_plausibility reads each finding's extract and record through it. Read from the changeset only; nothing extra is written to the file.") with { MinItems = 1 },
        ]),
        new("marriage", "The MARR fact a createOrUpdateSpouse writes on the family.",
        [
            Date, Place, Substructures,
            Citations("They cite the MARR fact."),
        ]),
        new DialectShape("factMatch", "A fact selector: the instance whose fields equal every field given.",
        [
            Str("value", "The instance's text payload, for a text fact or an attribute; \"Y\" for an event held undated and unplaced."),
            Str("date", "The instance's date, for an event or a dated attribute."),
            Str("place", "The instance's place, for an event or a placed attribute."),
        ]).NeverWritten(),
        new DialectShape("pathStep", "One step of a structure's path.",
        [
            Str("tag", "The tag, such as ADDR.", required: true),
            Str("value", "The payload of the one meant, where several have the tag."),
        ]).NeverWritten(),
        new("substructure", "A GEDCOM substructure under a fact or another structure.",
        [
            Str("tag", "The substructure's tag, e.g. TYPE.", required: true),
            Blankable(Str("value", "Its payload. On an existing fact, the values given for a tag replace the fact's others of that tag; an empty value removes the tag. DATE, PLAC and SOUR are written by their own fields and cannot be removed this way.", required: true)),
        ]),
        new("mediaFile", "One file of a media object.",
        [
            Str("path", "The file's path; media/ is prefixed to a relative path that lacks it.", required: true),
            Str("mediaType", "The MIME type, e.g. image/jpeg.", required: true),
            Str("medium", "The GEDCOM MEDI value, e.g. photo. _PORTRAIT, an extension value, marks an image as its person's portrait, shown on their card on the family page; every other image prints with the biography, full width when landscape and narrower and centered when tall."),
            Str("title", "The file's own title."),
        ]),
        new("mediaLink", "One person or family a media object is linked to: give person or family.",
        [
            Xref("person", "A person's xref."),
            Xref("family", "A family's xref."),
            Blankable(Str("title", "The link's title, overriding the object's. On an existing link an empty string removes it.")),
            new("portrait", DialectType.Boolean, "Move this link first among the target's media links. The family page's portrait is chosen by medium, not order: an image file whose medium is _PORTRAIT."),
        ]),
        new("mergeFact", "How one conflicting fact is resolved in a merge.",
        [
            Str("fact", "The GEDCOM tag.", required: true),
            Enum("keep", "\"survivor\", \"duplicate\", or \"value\" (default), which writes value, date and place. The side not kept is discarded with its citations; the ones to keep go in citations.", "survivor", "duplicate", "value"),
            Value, Date, Place, Substructures,
            Citations("They cite the fact that survives."),
        ]),
        new DialectShape("finding", "One findings-table entry: the evidence a reviewer weighs.",
        [
            Str("id", "The finding's id, which ops name in their findings.", required: true),
            new("item", DialectType.Integer, "The item the finding was drafted into; absent for a finding that is only cited, not drafted."),
            Str("extract", "The verbatim extract."),
            Obj("source", "findingSource", "The source the extract is from."),
            Objs("claims", "claim", "What the finding asserts, each graded."),
            Objs("grades", "grade", "Each text of the extract the changeset cites, once, with the one QUAY it carries; draft_package compares grades through it."),
            Obj("search", "search", "The search that found the finding's record, carried unchanged; never applied."),
            Obj("argument", "argument", "The finding's identity argument, carried unchanged."),
            Strs("corrections", "Why each held thing the finding changes is wrong; never applied."),
        ]).NeverWritten(),
        new DialectShape("search", "The search that found a finding's record, as it was run.",
        [
            Str("query", "The search as typed, or the part of a film or register read page by page."),
            Strs("filters", "Each filter as set."),
            new("hits", DialectType.Integer, "The results the search returned.") { Minimum = 0 },
            Obj("coverage", "searchCoverage", "The place and years the search covered."),
            Strs("spellings", "Every spelling of the name searched."),
        ]).NeverWritten(),
        new DialectShape("searchCoverage", "The place and years a search covered.",
        [
            Str("place", "The place searched."),
            new("from", DialectType.Integer, "The first year searched.") { Minimum = 1, Maximum = 9999 },
            new("to", DialectType.Integer, "The last year searched.") { Minimum = 1, Maximum = 9999 },
        ]).NeverWritten(),
        new DialectShape("grade", "One text of a finding's extract the changeset cites, and its grade.",
        [
            new("quay", DialectType.Integer, "The QUAY the text is cited at.") { Required = true, Minimum = 0, Maximum = 3 },
            Str("excerpt", "The part of the extract cited; absent when the whole extract is."),
        ]).NeverWritten(),
        new DialectShape("findingSource", "The source of a finding.",
        [
            Str("ref", "The source xref or placeholder the citations name."),
            Str("name", "The collection."),
            Str("author", "The author."),
            Str("publication", "The place, publisher and year."),
            Str("url", "The online location."),
            Str("itemUrl", "The web address of the item read."),
            Str("itemTitle", "The item's title."),
            Str("locator", "Where in the source, not its name or author; copied into each citation's page."),
            Str("accessed", "The access date."),
            Str("class", "The source class."),
            Str("information", "The information class."),
        ]).NeverWritten(),
        new DialectShape("claim", "One graded claim of a finding: a fact, or a relation.",
        [
            Str("record", "The fact's record."),
            Str("fact", "The fact's tag."),
            Str("date", "The fact's date."),
            Str("place", "The fact's place."),
            Str("value", "The fact's text value."),
            new("allowSurnameChange", DialectType.Boolean, "The finding allowed a surname change."),
            new("quay", DialectType.Integer, "The claim's QUAY.") { Minimum = 0, Maximum = 3 },
            Str("excerpt", "The part of the extract the claim's citation rests on, when narrower than the whole."),
            Str("class", "The source class, when the claim overrides it."),
            Str("information", "The information class, when the claim overrides it."),
            Str("replaceHeld", "Why the fact replaces the record's value."),
            Str("withdraw", "Why the fact is withdrawn."),
            Str("relation", "The relation kind: spouse, child or parent."),
            Str("person", "The relation's person; empty for a child relation."),
            Str("other", "The relation's other person."),
            Str("family", "The relation's family."),
            Str("role", "The relation's role."),
        ]).NeverWritten(),
        new DialectShape("argument", "A finding's identity argument.",
        [
            new("anchors", DialectType.StringOrObjectArray, "Why him: the anchoring facts, each a sentence or a classed anchor.") { Shape = "anchor" },
            Str("identity", "How the identity was resolved."),
            Objs("exclusions", "exclusion", "One entry per excluded rival."),
            Str("cautions", "Conflicts weighed."),
            Enum("difficulty", "How hard the identity was.", "low", "medium", "high"),
        ]).NeverWritten(),
        new DialectShape("anchor", "One classed anchor.",
        [
            new("class", DialectType.String, "A1 a stated relationship to a matched person; A2 the household maps onto a known family; A3 a spouse's name matches, with one party known; A4 name, place and date alone.")
            {
                Required = true, Values = ["A1", "A2", "A3", "A4"],
            },
            Str("text", "The anchor sentence.", required: true),
            Str("finding", "The finding whose record states the anchor, when it is not this finding."),
        ]).NeverWritten(),
        new DialectShape("exclusion", "One excluded rival.",
        [
            Str("name", "The rival's name."),
            Str("xref", "The rival's xref."),
            Obj("contradiction", "contradiction", "The fact that excludes the rival, as match_record reports it."),
            Str("fact", "The fact that excludes the rival."),
            Str("finding", "The finding that shows it."),
        ]).NeverWritten(),
        new DialectShape("contradiction", "A fact of the rival's tree record that conflicts with what the record states.",
        [
            new("field", DialectType.String, "The fact compared.")
            {
                Required = true, Values = ["sex", "birthYear", "deathYear", "eventYear", "birthPlace", "spouse", "parent", "recordPerson", "recordDeathYear", "aliveAfter", "minAge", "estimatedBirth"],
            },
            Str("record", "The record's side.", required: true),
            Str("tree", "The tree's side.", required: true),
        ]).NeverWritten(),
    ];

    static readonly Dictionary<string, DialectShape> ByName =
        Ops.Concat(Structures).ToDictionary(s => s.Name, StringComparer.Ordinal);

    public static DialectShape Shape(string name) => ByName[name];

    public static DialectShape? FindOp(string? op) => op is null ? null : Ops.FirstOrDefault(s => s.Name == op);
}
