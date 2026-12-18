using System.Text.Json;

namespace GedCore.Apply;

/// <summary>
/// CreateOrUpdate for the Person noun: creates the first person of a tree that holds none, as the item's people
/// declares them. Every later person joins the tree through a spouse, child or parent op, so none is left unlinked.
/// An existing person is a no-op; their facts are written by the other ops.
/// </summary>
public sealed class CreateOrUpdatePersonOp : ChangeOp
{
    public override string Kind => "createOrUpdatePerson";

    public required PersonRef Person { get; init; }

    internal override IEnumerable<string> CitedSources => Person.Facts.SelectMany(f => f.Citations).Select(c => c.Source);

    internal static CreateOrUpdatePersonOp Read(JsonElement el, IReadOnlyDictionary<string, PersonRef> people) => new()
    {
        Person = PersonRef.Read(el, "person", people)
                 ?? throw new JsonException("createOrUpdatePerson: required field 'person' missing"),
    };

    string Context => $"{Kind} {Person.Xref}";

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        if (ctx.Existing(Person.Xref) is null && HoldsAPerson(ctx))
        {
            errors.Add($"{Context}: the tree already holds a person; createOrUpdatePerson adds only the first person of an " +
                       "empty tree. Link a new person to the tree with createOrUpdateSpouse, createOrUpdateChild or createOrUpdateParent");
            return;
        }

        var person = Resolve.Person(ctx, Person);
        if (person.Error is not null) { errors.Add($"{Context}: {person.Error}"); return; }
        OpChecks.InlineFactsValid(ctx, Context, Person, errors);
        if (person.Hit == PersonHit.Create) ctx.Planned.Add(Person.Xref);
    }

    // People this run creates count too, so a changeset cannot add two unlinked people.
    static bool HoldsAPerson(ResolutionContext ctx) =>
        ctx.RecordsOfType("INDI").Any() || ctx.Placeholders.PersonTokens().Any();

    internal override void Apply(ApplyState state, List<string> log)
    {
        var person = state.ResolvePersonRef(Person);
        if (state.Doc.ByXref.ContainsKey(person.Xref))
        {
            log.Add($"{Context}: no-op (already in the tree)");
            return;
        }
        Kin.EnsurePerson(state, person, log);
    }
}
