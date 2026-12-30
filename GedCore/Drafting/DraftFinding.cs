using System.Text.Json.Nodes;

namespace GedCore.Drafting;

/// <summary>
/// Where a finding came from. <see cref="Name"/> is the collection (one source record is
/// minted per collection and author); <see cref="Locator"/> becomes each citation's page verbatim.
/// A null locator cites a held citation that has no page.
/// </summary>
public sealed record DraftSource(
    string Name, string? Author, string? Url, string? Locator, string? Accessed, string Class, string Information)
{
    /// <summary>An existing source record named by xref, cited instead of the one its title and author would find.</summary>
    public string? Ref { get; init; }

    /// <summary>The place, publisher and year, written as a new source's PUBL.</summary>
    public string? Publication { get; init; }

    /// <summary>The web address and title of the item read, linked from each of the finding's citations.</summary>
    public string? ItemUrl { get; init; }

    public string? ItemTitle { get; init; }
}

/// <summary>
/// One fact the author asserts from a finding: the value is the author's judgement, the grade is
/// per fact, and <see cref="Excerpt"/> narrows the citation's extract when the whole finding's would over-quote.
/// <see cref="Class"/> and <see cref="Information"/> override the source's when this fact differs.
/// A text fact (a NAME) carries its <see cref="Value"/> instead of a date and place. A <see cref="CiteOnly"/> fact
/// only adds this finding's citation to a fact the record already holds; its date and place then select the instance.
/// </summary>
public sealed record DraftFact(
    string Record, string Tag, string? Date, string? Place, int Quay,
    string? Class, string? Information, string? Excerpt, string? Value = null)
{
    public IReadOnlyList<DraftSubstructure> Substructures { get; init; } = [];
    public string? ReplacedCitations { get; init; }
    public bool CiteOnly { get; init; }
    public bool AllowSurnameChange { get; init; }

    /// <summary>The author's reason for writing this value over the one the record holds, even one that is more specific or better cited.</summary>
    public string? ReplaceHeld { get; init; }

    /// <summary>The author's reason for deleting the fact the record holds (date and place select the instance); nothing replaces it.</summary>
    public string? Withdraw { get; init; }

    /// <summary>Other findings whose records also support this fact, each cited as its own record; none of them is drafted.</summary>
    public IReadOnlyList<DraftCite> Cites { get; init; } = [];

    /// <summary>The author's comment on this finding's citation of the fact, printed after the source in its footnote.</summary>
    public string? Commentary { get; init; }

    /// <summary>
    /// The fact takes only <see cref="Commentary"/>, as a citation of no source on the fact the record holds;
    /// it asserts nothing and is not cited from this finding, so it has no grade.
    /// </summary>
    public bool CommentaryOnly { get; init; }

    /// <summary>With <see cref="CiteOnly"/>: the held page of this finding's source that the finding's locator corrects.</summary>
    public string? ReplacesPage { get; init; }

    /// <summary>Whether this finding's own source is cited on the fact.</summary>
    public bool CitesFinding => Withdraw is null && !CommentaryOnly;

    /// <summary>A NAME typed as other than the birth name is added beside the primary name, never written over it.</summary>
    public bool IsAlternateName => Tag == "NAME" && Substructures.Any(s =>
        s.Tag == "TYPE" && s.Value.Length > 0 && !s.Value.Equals("BIRTH", StringComparison.OrdinalIgnoreCase));
}

/// <summary>An extra line under a fact, such as the TYPE of an EVEN.</summary>
public sealed record DraftSubstructure(string Tag, string Value);

/// <summary>
/// One entry of a biography: a note on a person whose <see cref="Text"/> the author wrote and whose <see cref="Cites"/> name the
/// findings that support it. A note stands beside the findings, not inside one. <see cref="Replace"/> names a held note to rewrite,
/// <see cref="After"/> the note it follows, and <see cref="Match"/> the held note a <see cref="Withdraw"/>al deletes; each names
/// its note by the start of its text. A withdrawal has no text of its own.
/// </summary>
public sealed record DraftNote(string Record, string Text)
{
    public IReadOnlyList<DraftCite> Cites { get; init; } = [];
    public string? Replace { get; init; }
    public string? After { get; init; }
    public string? Match { get; init; }

    /// <summary>The author's reason for deleting the note <see cref="Match"/> names; nothing replaces it.</summary>
    public string? Withdraw { get; init; }

    public bool IsWithdrawal => Withdraw is not null;

    public static DraftNote Withdrawal(string record, string match, string reason) =>
        new(record, "") { Match = match, Withdraw = reason };
}

/// <summary>
/// A citation of a finding's record: the finding it cites (none on a fact or relation's own claim), graded on its own,
/// optionally with a narrower extract. The cited finding lends only its source, locator and extract; it is not drafted.
/// <see cref="Commentary"/> is the author's comment printed after that source in the footnote.
/// </summary>
public sealed record DraftCite(string? Finding, int Quay, string? Excerpt, string? Commentary = null)
{
    /// <summary>On a note's cite: the held page of the cited finding's source on the note that the finding's locator corrects.</summary>
    public string? ReplacesPage { get; init; }
}

public sealed record DraftTarget(string Xref, string? Card, string? Name);

/// <summary>A person the changeset creates, named by a placeholder xref such as "@NewI1@".</summary>
public sealed record DraftPerson(string Xref, string Name, string? Sex);

/// <summary>How one conflicting fact of a merge is settled; <see cref="Keep"/> is "survivor", "duplicate" or "value".</summary>
public sealed record DraftMergeFact(string Fact, string? Keep, string? Value, string? Date, string? Place);

/// <summary>
/// A change the finding justifies to what the tree already holds, citing nothing: a held citation removed or given
/// commentary, or a source record corrected. <see cref="Reason"/> says why.
/// </summary>
public sealed record DraftCorrection(string Kind, string Reason, string Source)
{
    public const string RemoveCitation = "remove-citation";
    public const string CommentCitation = "comment-citation";
    public const string CorrectSource = "correct-source";
    public const string CorrectText = "correct-text";

    /// <summary>With <see cref="NewText"/>, the words of a held citation's text that a correct-text correction replaces.</summary>
    public string? OldText { get; init; }

    public string? NewText { get; init; }

    public string Record { get; init; } = "";

    /// <summary>With <see cref="Date"/> and <see cref="Place"/>, the fact that holds the citation.</summary>
    public string? Fact { get; init; }

    public string? Date { get; init; }
    public string? Place { get; init; }

    /// <summary>The start of the text of the note that holds the citation.</summary>
    public string? Note { get; init; }

    /// <summary>The citation is the record's own.</summary>
    public bool RecordLevel { get; init; }

    public string? Page { get; init; }
    public int? Quay { get; init; }
    public string? Commentary { get; init; }

    // A source's corrected fields; "" clears the field.
    public string? Author { get; init; }
    public string? Title { get; init; }
    public string? Publication { get; init; }
    public string? Abbr { get; init; }
    public string? SourceNote { get; init; }
}

/// <summary>
/// A link the finding establishes, in the dialect's own terms: <see cref="Spouse"/> (Person and Other as partners),
/// <see cref="Child"/> (Other is a child of Family, seeded by Husb and Wife; with From the child leaves that family),
/// <see cref="Parent"/> (Other is Person's parent in Role), or a link the finding removes:
/// <see cref="UnlinkChild"/> (Other leaves Family), <see cref="UnlinkParent"/> (Person loses the parent in Role),
/// <see cref="UnlinkSpouse"/> (Person and Other stop being partners in Family), <see cref="DeleteFamily"/>,
/// <see cref="DeletePerson"/> or <see cref="Merge"/> (Other is folded into Person). A removal carries no citation. A <see cref="CommentaryOnly"/> relation adds only a comment citing no source to a link
/// the tree already holds.
/// </summary>
public sealed record DraftRelation(
    string Kind, string Person, string Other, string? Family, string? Role, string? Husb, string? Wife, int Quay)
{
    public const string Spouse = "spouse";
    public const string Child = "child";
    public const string Parent = "parent";
    public const string UnlinkChild = "unlink-child";
    public const string UnlinkParent = "unlink-parent";
    public const string UnlinkSpouse = "unlink-spouse";
    public const string DeleteFamily = "delete-family";
    public const string DeletePerson = "delete-person";
    public const string Merge = "merge";

    public static readonly IReadOnlyList<string> RemovalKinds = [UnlinkChild, UnlinkParent, UnlinkSpouse, DeleteFamily, DeletePerson, Merge];

    /// <summary>For a <see cref="Merge"/>, how conflicting facts are settled.</summary>
    public IReadOnlyList<DraftMergeFact> Resolutions { get; init; } = [];

    public IReadOnlyList<string> NotDuplicateOf { get; init; } = [];

    /// <summary>A narrower extract than the finding's for this link's citation.</summary>
    public string? Excerpt { get; init; }

    /// <summary>For a <see cref="Child"/> relation, the existing family the child is moved out of.</summary>
    public string? From { get; init; }

    /// <summary>Other findings whose records also support this link, each cited on the family as its own record; none of them is drafted.</summary>
    public IReadOnlyList<DraftCite> Cites { get; init; } = [];

    /// <summary>The author's comment on this finding's citation of the link, printed after the source in the family's footnote.</summary>
    public string? Commentary { get; init; }

    /// <summary>The relation takes only <see cref="Commentary"/>, as a citation of no source on the family of a link the tree holds.</summary>
    public bool CommentaryOnly { get; init; }

    /// <summary>The held page of this finding's source on the family that the finding's locator corrects.</summary>
    public string? ReplacesPage { get; init; }

    public bool IsRemoval => RemovalKinds.Contains(Kind);

    /// <summary>Whether this finding's own source is cited on the link.</summary>
    public bool CitesFinding => !IsRemoval && !CommentaryOnly;
}

/// <summary>The years and place a search covered, <see cref="From"/> to <see cref="To"/> inclusive.</summary>
public sealed record DraftCoverage(string Place, int From, int To);

/// <summary>
/// A search as it was run: the <see cref="Query"/> typed, each filter set, the results it returned, what it covered and
/// every spelling of the name tried.
/// </summary>
public sealed record DraftSearch(string Query, IReadOnlyList<string> Filters, int Hits, DraftCoverage Coverage, IReadOnlyList<string> Spellings);

public sealed record DraftFinding(
    string Id, DraftSource Source, string Extract, DraftTarget Target, IReadOnlyList<DraftFact> Facts)
{
    /// <summary>A <see cref="Purpose"/>: the finding's record is cited by a biography note entry, whatever else it asserts.</summary>
    public const string BiographyPurpose = "biography";

    /// <summary>A <see cref="Purpose"/>: a search that found nothing, kept for the reviewer and never drafted, cited or scored.</summary>
    public const string DeadEndPurpose = "dead-end";

    /// <summary>How the finding will be used, when it declares it; see <see cref="BiographyPurpose"/> and <see cref="DeadEndPurpose"/>.</summary>
    public string? Purpose { get; init; }

    public bool IsForBiography => Purpose == BiographyPurpose;

    public bool IsDeadEnd => Purpose == DeadEndPurpose;

    /// <summary>The search that found the record, or that found nothing on a dead end; null when the finding gives none.</summary>
    public DraftSearch? Search { get; init; }

    /// <summary><see cref="Search"/> exactly as the finding wrote it; carried into the changeset unchanged.</summary>
    public JsonObject? SearchJson { get; init; }

    public IReadOnlyList<DraftPerson> People { get; init; } = [];
    public IReadOnlyList<string> ExistingPeople { get; init; } = [];
    public IReadOnlyList<DraftRelation> Relations { get; init; } = [];
    public IReadOnlyList<DraftCorrection> Corrections { get; init; } = [];

    /// <summary>The ids of the other findings this one's facts and relations cite.</summary>
    public IEnumerable<string> CitedIds =>
        Facts.SelectMany(f => f.Cites).Concat(Relations.SelectMany(r => r.Cites))
            .Select(c => c.Finding).OfType<string>().Where(id => id != Id).Distinct(StringComparer.Ordinal);

    /// <summary>Whether the finding asserts anything of its own; one that does not exists only to be cited.</summary>
    public bool HasClaims => Facts.Count > 0 || Relations.Count > 0 || Corrections.Count > 0;

    /// <summary>Why the records concern this person and not a same-named rival, exactly as correlation wrote it; carried into the changeset unchanged.</summary>
    public JsonObject? Argument { get; init; }
}

/// <summary>Something the compiler did or left undone; <see cref="Kind"/> is one of <see cref="DraftDecisionKinds.All"/>.</summary>
public sealed record DraftDecision(string Kind, string Detail, IReadOnlyList<string> Findings)
{
    /// <summary>The dead end given with the findings, from which nothing was drafted.</summary>
    public static DraftDecision DeadEnd(DraftFinding deadEnd) =>
        new(DraftDecisionKinds.DeadEnd, $"{deadEnd.Id} is a search that found nothing; nothing is drafted from it", [deadEnd.Id]);
}

public static class DraftDecisionKinds
{
    public const string ReusedSource = "reused-source";
    public const string MintedSource = "minted-source";
    public const string MintedPerson = "minted-person";

    /// <summary>Not emitted: a drafted citation quotes nothing to merge. Kept so earlier draft reports still validate.</summary>
    public const string MergedCitation = "merged-citation";
    public const string KeptCitation = "kept-citation";
    public const string DroppedSeed = "dropped-seed";
    public const string Resolved = "resolved";
    public const string Open = "open";

    /// <summary>A paragraph the person's name still prints in the biography of a person the draft writes notes for.</summary>
    public const string AlsoPrints = "also-prints";

    /// <summary>A dead end given with the findings, which drafts nothing.</summary>
    public const string DeadEnd = "dead-end";

    public static readonly IReadOnlyList<string> All =
        [ReusedSource, MintedSource, MintedPerson, MergedCitation, KeptCitation, DroppedSeed, Resolved, Open, AlsoPrints, DeadEnd];
}
