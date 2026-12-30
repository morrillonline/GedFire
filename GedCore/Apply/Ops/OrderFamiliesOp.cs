using System.Text.Json;

namespace GedCore.Apply;

/// <summary>
/// Reorders a person's FAMS pointers, the order a family page numbers undated marriages in. The list names every
/// family the person is a partner in, so an order never drops or adds a link.
/// </summary>
public sealed class OrderFamiliesOp : ChangeOp
{
    public override string Kind => "orderFamilies";

    public required string Person { get; init; }
    public required IReadOnlyList<string> Families { get; init; }

    internal static OrderFamiliesOp Read(JsonElement el) => new()
    {
        Person = JsonRead.Req(el, "person", "orderFamilies"),
        Families = JsonRead.StrArray(el, "families"),
    };

    private string Context => $"{Kind} {Person}";

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        if (!ctx.Known(Person)) { errors.Add($"{Context}: target not in file"); return; }
        if (Families.Distinct(StringComparer.Ordinal).Count() != Families.Count)
            errors.Add($"{Context}: families names a family twice");
        // A family an earlier op links is checked when the op applies.
        if (ctx.Existing(Person) is { } person && !Families.Any(Placeholder.IsPlaceholder) && !NamesEveryFamily(person, Families))
            errors.Add(Mismatch(person));
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        var person = state.Doc.ByXref[state.Resolve(Person)];
        var order = Families.Select(state.Resolve).ToList();
        if (!NamesEveryFamily(person, order)) throw new InvalidOperationException(Mismatch(person));

        var links = person.ChildrenByTag("FAMS").ToList();
        var sorted = order.Select(family => links.First(l => l.Value == family)).ToList();
        if (sorted.SequenceEqual(links))
        {
            log.Add($"{Context}: no-op (already in that order)");
            return;
        }
        var slots = links.Select(link => person.Children.IndexOf(link)).ToList();
        foreach (var (slot, link) in slots.Zip(sorted)) person.Children[slot] = link;
        state.Mutated();
        state.Touch(person);
        log.Add($"{Context}: families now {string.Join(", ", order)}");
    }

    private static bool NamesEveryFamily(GedRecord person, IReadOnlyList<string> order) =>
        person.ChildrenByTag("FAMS").Select(f => f.Value).Order(StringComparer.Ordinal).SequenceEqual(order.Order(StringComparer.Ordinal));

    private string Mismatch(GedRecord person) =>
        $"{Context}: families must name each family the person is a partner in once: {string.Join(", ", person.ChildrenByTag("FAMS").Select(f => f.Value))}";
}
