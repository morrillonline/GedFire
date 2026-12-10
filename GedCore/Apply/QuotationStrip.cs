namespace GedCore.Apply;

/// <summary>
/// What a changeset made only of <see cref="DeleteCitationTextOp"/>s removes: so many citations' quoted text, so many
/// characters in all. Such a changeset changes no fact, date, place, name, relation, grade, commentary or note text.
/// </summary>
public sealed record QuotationStrip(int Citations, int Characters)
{
    /// <summary>The strip the ops make, or null when any of them does something else, or there are none.</summary>
    public static QuotationStrip? Of(IReadOnlyCollection<ChangeOp> ops) =>
        ops.Count > 0 && ops.All(op => op is DeleteCitationTextOp)
            ? new QuotationStrip(ops.Count, ops.Cast<DeleteCitationTextOp>().Sum(op => op.Text.Length))
            : null;
}

/// <summary>
/// What a changeset made only of <see cref="DeleteCitationPagePartOp"/>s changes: so many citations' pages, each losing
/// one part. Such a changeset changes no fact, date, place, name, relation, grade, commentary, quotation or note text.
/// </summary>
public sealed record PageStrip(int Pages)
{
    /// <summary>The pages the ops rewrite, or null when any of them does something else, or there are none.</summary>
    public static PageStrip? Of(IReadOnlyCollection<ChangeOp> ops) =>
        ops.Count > 0 && ops.All(op => op is DeleteCitationPagePartOp) ? new PageStrip(ops.Count) : null;
}
