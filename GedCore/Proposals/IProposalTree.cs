namespace GedCore.Proposals;

/// <summary>A fact the tree holds on a person or family; <see cref="Value"/> is an attribute's text, such as an occupation.</summary>
public sealed record HeldFact(string Tag, string? Date, string? Place, string? Value = null);

/// <summary>A marriage the tree holds: its family, the spouse's name, and the marriage itself when one is recorded.</summary>
public sealed record HeldMarriage(string Family, string? Spouse, HeldFact? Marriage);

/// <summary>A person the tree holds, as a proposal's entry prints them before a changeset writes on them.</summary>
public sealed record HeldPerson(string Name, IReadOnlyList<HeldFact> Facts, IReadOnlyList<HeldMarriage> Marriages, IReadOnlyList<string> Notes);

/// <summary>A family the tree holds: its partners' xrefs.</summary>
public sealed record HeldFamily(string? Husband, string? Wife);

/// <summary>Lines a family page prints, under a heading that says where on which page.</summary>
public sealed record PrintedBlock(string Heading, IReadOnlyList<string> Lines);

/// <summary>What a proposal reads of the tree, so that it can show what a changeset writes beside what is already held.</summary>
public interface IProposalTree
{
    /// <summary>The person with this xref, or null when the tree holds none.</summary>
    HeldPerson? Person(string xref);

    /// <summary>The family with this xref, or null when the tree holds none.</summary>
    HeldFamily? Family(string xref);

    /// <summary>The title of the source with this xref, or null when the tree holds none.</summary>
    string? SourceTitle(string xref);
}
