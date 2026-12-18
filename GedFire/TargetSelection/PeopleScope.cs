using GedFire.Gen;

namespace GedFire.TargetSelection;

/// <summary>
/// The scope of a study that names its people, such as an ancestor, descendant or lineage study: a listed person gets
/// every card, anyone else none.
/// </summary>
public sealed class PeopleScope(IEnumerable<string> xrefs) : ICardScope
{
    readonly HashSet<string> _xrefs = new(xrefs, StringComparer.Ordinal);

    public string? WithheldReason(GedIndividual person, CardType cardType, GedFamily? family = null) =>
        _xrefs.Contains(person.Xref) ? null : ICardScope.ReasonPrefix + "not one of the study's people";
}
