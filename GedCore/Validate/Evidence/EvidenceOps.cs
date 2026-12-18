using GedCore.Apply;

namespace GedCore.Validate.Evidence;

/// <summary>Reads the people and citations a changeset op names, whatever its kind.</summary>
internal static class EvidenceOps
{
    /// <summary>Every citation the op carries: its own, its family's, its marriage's and its new person's facts'.</summary>
    public static IEnumerable<Citation> CitationsOf(ChangeOp op) => op switch
    {
        CreateOrUpdateVitalOp v => v.Citations,
        CreateOrUpdateSpouseOp s => [.. s.FamilyCitations, .. s.MarriageCitations, .. s.Spouse.Facts.SelectMany(f => f.Citations)],
        CreateOrUpdateChildOp c => [.. c.FamilyCitations, .. c.Child.Facts.SelectMany(f => f.Citations)],
        CreateOrUpdateParentOp p => [.. p.FamilyCitations, .. p.Parent.Facts.SelectMany(f => f.Citations)],
        CreateOrUpdatePersonOp p => [.. p.Person.Facts.SelectMany(f => f.Citations)],
        CreateOrUpdateNoteOp n => n.Citations,
        CreateOrUpdateCitationOp c => c.Citations,
        _ => [],
    };

    /// <summary>Whether an op names the person in any of its person fields.</summary>
    public static bool Names(ChangeOp op, string xref) => op switch
    {
        CreateOrUpdateSpouseOp s => s.Person == xref || s.Spouse.Xref == xref,
        CreateOrUpdateChildOp c => c.Child.Xref == xref || c.Husb == xref || c.Wife == xref,
        CreateOrUpdateParentOp p => p.Person == xref || p.Parent.Xref == xref,
        CreateOrUpdatePersonOp p => p.Person.Xref == xref,
        CreateOrUpdateVitalOp v => v.Record == xref,
        CreateOrUpdateNoteOp n => n.Record == xref,
        _ => false,
    };

    /// <summary>The person a relationship op places, or createOrUpdatePerson creates, new or existing.</summary>
    public static IEnumerable<PersonRef> PeopleOf(ChangeOp op) => op switch
    {
        CreateOrUpdateSpouseOp s => [s.Spouse],
        CreateOrUpdateChildOp c => [c.Child],
        CreateOrUpdateParentOp p => [p.Parent],
        CreateOrUpdatePersonOp p => [p.Person],
        _ => [],
    };
}
