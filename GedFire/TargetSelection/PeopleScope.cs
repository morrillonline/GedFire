using GedFire.Gen;

namespace GedFire.TargetSelection;

/// <summary>
/// The scope of a study that names its people, such as an ancestor, descendant or lineage study: a listed person gets
/// every card, anyone else none.
/// </summary>
public sealed class PeopleScope(IEnumerable<string> xrefs) : ICardScope
{
    readonly HashSet<string> _xrefs = new(xrefs, StringComparer.Ordinal);

    public bool Lists(string xref) => _xrefs.Contains(xref);

    /// <summary>This scope with <paramref name="more"/> people listed too.</summary>
    public PeopleScope Including(IEnumerable<string> more) => new(_xrefs.Concat(more));

    public string? WithheldReason(GedIndividual person, CardType cardType, GedFamily? family = null) =>
        Lists(person.Xref) ? null : ICardScope.ReasonPrefix + "not one of the study's people";
}
