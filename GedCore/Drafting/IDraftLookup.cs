namespace GedCore.Drafting;

/// <summary>Finds sources the document already holds.</summary>
public interface ISourceCatalog
{
    /// <summary>The xref of an existing source with this title (compared by collection identity) and author, or null.</summary>
    string? FindSource(string title, string? author);

    /// <summary>The source record with this xref, or null when the document holds no such source or the lookup cannot say.</summary>
    ExistingSource? SourceRecord(string xref) => null;
}

/// <summary>A source record the document holds.</summary>
public sealed record ExistingSource(string Title, string? Author);

/// <summary>Names the people the document already holds.</summary>
public interface IPersonNames
{
    /// <summary>The recorded name of a person, or null when the xref is not a known person.</summary>
    string? PersonName(string xref);

    string? PersonSurname(string xref) => GedNamePayload.Split(PersonName(xref)).Surname;

    bool HasPerson(string xref) => PersonName(xref) is not null;
}

/// <summary>What the document already says about a record's facts and notes.</summary>
public interface IRecordHistory
{
    /// <summary>Every existing instance of a fact tag on a record, empty when there are none.</summary>

    IReadOnlyList<ExistingFact> FactsOn(string record, string tag);

    /// <summary>The person's first NAME payload when the record holds more than one, otherwise null.</summary>
    string? PrimaryNameAmongSeveral(string record) => null;

    /// <summary>The citations held where the correction says, or null when the lookup cannot say.</summary>
    IReadOnlyList<ExistingCitation>? CitationsOn(DraftCorrection correction) => null;

    /// <summary>The text of every note already on a record.</summary>
    IReadOnlyList<string> NotesOn(string record);

    /// <summary>
    /// Every paragraph the person's name contributes to the biography on the family page, in page order: the generator's
    /// own list, so a withdrawal reaches whatever the page prints.
    /// </summary>
    IReadOnlyList<PrintedNameText> NameTextsOn(string record) => [];
}

/// <summary>Where a paragraph the name prints is held, which decides how it is removed.</summary>
public enum PrintedNameTextKind
{
    /// <summary>A NOTE under the NAME; it is deleted with its citations.</summary>
    NameNote,

    /// <summary>The text of a citation of a source marked NOCITATION, such as the Personal note; the citation exists only to carry it and is deleted.</summary>
    PersonalNoteCitation,

    /// <summary>Text of a real source's citation, marked to print inline; the citation stays and loses only its text.</summary>
    InlineCitationText,
}

/// <summary>One paragraph a person's name contributes to the biography.</summary>
/// <param name="HeldText">The text exactly as held: the note's text, or the citation's DATA.TEXT with its markers.</param>
/// <param name="Text">The paragraph as the page prints it.</param>
/// <param name="Source">The cited source of a citation text; null for a note.</param>
public sealed record PrintedNameText(
    PrintedNameTextKind Kind, string HeldText, string Text, string? Source = null, string? Page = null, int? Quay = null)
{
    /// <summary>What the paragraph is, for a message that then quotes the start of its text.</summary>
    public string Label => Kind == PrintedNameTextKind.NameNote ? "the note on the name" : $"the citation text of {Source} on the name";
}

/// <summary>What the document says about families: who is a child of one, and which families a couple share.</summary>
public interface IFamilyRecords
{
    /// <summary>Whether the document lists the person as a child of the family; null when it cannot say (a record it does not hold, or a lookup that does not track families).</summary>
    bool? IsChildOf(string child, string family) => null;

    /// <summary>The families in which both people are partners, in xref order; empty when there are none or the lookup does not track families.</summary>
    IReadOnlyList<string> FamiliesOfCouple(string partner, string otherPartner) => [];
}

/// <summary>What the document holds that an identity argument is checked against.</summary>
public interface IIdentityEvidence
{
    /// <summary>Whether the xref is a family record; null when the lookup cannot say.</summary>
    bool? IsFamily(string xref) => null;

    /// <summary>
    /// The tree's side of a contradiction on <paramref name="field"/> for the person, written as match_record writes it, as
    /// <see cref="HeldValue.Value"/> (null when the tree holds none); null when the lookup cannot say.
    /// </summary>
    HeldValue? ContradictionValue(string person, string field) => null;
}

/// <summary>A value the document holds; <see cref="Value"/> is null when it holds none.</summary>
public sealed record HeldValue(string? Value);

/// <summary>Everything a draft needs to know about the document it will be applied to.</summary>
public interface IDraftLookup : ISourceCatalog, IPersonNames, IRecordHistory, IFamilyRecords, IIdentityEvidence, GedCore.Apply.IExistingRelatives
{
    /// <summary>Whether the document holds a record with this xref; null when the lookup cannot say.</summary>
    bool? HasRecord(string xref) => null;

    /// <summary>Whether the document holds any person; null when the lookup cannot say.</summary>
    bool? HoldsPeople => null;

    /// <summary>The media object with this xref, or null when the document holds none or the lookup cannot say.</summary>
    ExistingMedia? MediaRecord(string xref) => null;
}

/// <summary>A media object the document holds: its own title and its files, each path unescaped as an op names it.</summary>
public sealed record ExistingMedia(string? Title, IReadOnlyList<DraftMediaFile> Files);

/// <summary>One fact instance the document already holds, with the citations on it.</summary>
public sealed record ExistingFact(string? Date, string? Place, IReadOnlyList<ExistingCitation> Citations, string? Value = null);

/// <summary>A citation the document already holds on a fact; <paramref name="Title"/> names the source in prose.</summary>
public sealed record ExistingCitation(string Source, string? Page, string? DataText, int? Quay, string? Title = null)
{
    /// <summary>The citation's DATA.TEXT exactly as held, markers included.</summary>
    public string? HeldText { get; init; }
}
