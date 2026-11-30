using System.Text.Json;

namespace GedCore.Apply;

/// <summary>
/// Delete for the Person noun: removes the INDI record and every pointer to it (partner and child links, ASSO).
/// A family left with no partners or children is deleted. Absent → no-op.
/// </summary>
public sealed class DeletePersonOp : ChangeOp
{
    public override string Kind => "deletePerson";

    public required string Person { get; init; }

    internal static DeletePersonOp Read(JsonElement el) => new()
    {
        Person = JsonRead.Req(el, "person", "deletePerson"),
    };

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        if (OpChecks.RejectVoid($"{Kind} {Person}", Person, errors)) return;
        if (ctx.Existing(Person) is { Tag: not "INDI" })
            errors.Add($"{Kind} {Person}: not an INDI record");
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        string xref = state.Resolve(Person);
        var person = state.Doc.ByXref.GetValueOrDefault(xref);
        if (person is null)
        {
            log.Add($"{Kind} {xref}: no-op (absent)");
            return;
        }

        state.RemoveRecord(person);
        var unlinked = PointerSweep.Remove(state, xref);
        log.Add($"{Kind} {xref}: deleted ({unlinked.Values.Sum()} link(s) removed)");
        foreach (var family in unlinked.Keys.Where(r => r.Tag == "FAM"))
            Kin.CleanupFamilyIfEmpty(state, family, log);
    }
}

/// <summary>
/// Delete for the Family noun: removes the FAM record, its facts and citations with it, and every pointer to it.
/// The partners and children stay in the file. Absent → no-op.
/// </summary>
public sealed class DeleteFamilyOp : ChangeOp
{
    public override string Kind => "deleteFamily";

    public required string Family { get; init; }

    internal static DeleteFamilyOp Read(JsonElement el) => new()
    {
        Family = JsonRead.Req(el, "family", "deleteFamily"),
    };

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        if (OpChecks.RejectVoid($"{Kind} {Family}", Family, errors)) return;
        if (ctx.Existing(Family) is { Tag: not "FAM" })
            errors.Add($"{Kind} {Family}: not a FAM record");
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        string xref = state.Resolve(Family);
        var family = state.Doc.ByXref.GetValueOrDefault(xref);
        if (family is null)
        {
            log.Add($"{Kind} {xref}: no-op (absent)");
            return;
        }

        state.RemoveRecord(family);
        int unlinked = PointerSweep.Remove(state, xref).Values.Sum();
        log.Add($"{Kind} {xref}: deleted ({unlinked} link(s) removed)");
    }
}
