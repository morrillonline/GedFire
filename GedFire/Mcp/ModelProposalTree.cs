using GedCore;
using GedCore.Proposals;
using GedFire.Gen;

namespace GedFire.Mcp;

/// <summary>What a proposal reads of the tree, from the document model: each person's facts, marriages and notes, each family's couple.</summary>
public sealed class ModelProposalTree(GedModel model) : IProposalTree
{
    public HeldPerson? Person(string xref)
    {
        if (!model.Individuals.TryGetValue(xref, out var person)) return null;
        var facts = new[] { person.Birth, person.Death }.OfType<GedEvent>()
            .Concat(person.OtherEvents).Concat(person.Census).Concat(person.Attributes)
            .Select(Fact).ToList();
        var marriages = person.FamSpouse.Select(f => new HeldMarriage(
            f.Xref, f.SpouseOf(person) is { } spouse ? GedNamePayload.Plain(spouse.Fullname) : null, f.Marriage is { } m ? Fact(m) : null)).ToList();
        return new HeldPerson(GedNamePayload.Plain(person.Fullname), facts, marriages, [.. person.NarrativeNotes.Select(n => n.Text)]);
    }

    public HeldFamily? Family(string xref) =>
        model.Families.TryGetValue(xref, out var family) ? new HeldFamily(family.Husband?.Xref, family.Wife?.Xref) : null;

    public string? SourceTitle(string xref) =>
        model.Sources.TryGetValue(xref, out var source) && source.Title.Length > 0 ? source.Title : null;

    static HeldFact Fact(GedEvent e) => new(e.Tag, Empty(e.Date), Empty(e.Place), Empty(e.Value));

    static string? Empty(string value) => value.Length == 0 ? null : value;
}
