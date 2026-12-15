namespace GedCore.Proposals;

/// <summary>The names a proposal gives records: the tree's, the new people a changeset declares, and a family's couple.</summary>
internal sealed class ProposalNames(IProposalTree? tree)
{
    public string Of(string? xref, ParsedChangeset changeset)
    {
        if (xref is null) return "";
        if (tree?.Person(xref) is { } person) return person.Name;
        if (changeset.People.TryGetValue(xref, out string? declared)) return declared;
        if (Couple(xref, changeset) is var (husband, wife) && (husband ?? wife) is not null)
            return string.Join(" and ", new[] { husband, wife }.OfType<string>().Select(p => Of(p, changeset)));
        return xref;
    }

    /// <summary>A family's partners: the tree's, else those the changeset places in it.</summary>
    public (string? Husband, string? Wife) Couple(string family, ParsedChangeset changeset) =>
        tree?.Family(family) is { } held ? (held.Husband, held.Wife)
        : changeset.Families.TryGetValue(family, out var couple) ? couple
        : (null, null);

    public bool IsFamily(string xref, ParsedChangeset changeset) =>
        tree?.Family(xref) is not null || changeset.Families.ContainsKey(xref) || xref.StartsWith("@NewF", StringComparison.Ordinal);

    /// <summary>A person the entry presents: one the tree or the changeset holds, or, with no tree to ask, anything not a family.</summary>
    public bool IsPerson(string xref, ParsedChangeset changeset) =>
        xref != GedRecord.VoidPointer && !IsFamily(xref, changeset)
        && (tree is null || tree.Person(xref) is not null || changeset.People.ContainsKey(xref));

    public HeldPerson? Held(string xref) => tree?.Person(xref);

    public string Source(string? xref, ParsedChangeset changeset) =>
        xref is null ? "" : changeset.NewSources.GetValueOrDefault(xref) ?? tree?.SourceTitle(xref) ?? xref;
}
