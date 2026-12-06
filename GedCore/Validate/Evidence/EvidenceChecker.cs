using GedCore.Apply;

namespace GedCore.Validate.Evidence;

/// <summary>
/// A dry run's result, with the changeset it ran and the item numbers it selected, for the evidence checks.
/// <see cref="Findings"/> are the findings the changeset was drafted from; null when the caller supplied none.
/// </summary>
public sealed record EvidenceRequest(ApplyResult Result, Changeset Changeset, string ChangesetJson, IReadOnlyCollection<int> Items)
{
    public IReadOnlyList<EvidenceFinding>? Findings { get; init; }
    public EvidenceOptions Options { get; init; } = EvidenceOptions.None;
}

/// <summary>
/// The evidence checks check_plausibility runs on top of the plausibility rules: tests a reviewer would otherwise make by
/// hand, comparing each write with the text and records it cites (GEN5xx and GEN6xx). None blocks a changeset: each is a
/// Warning, or Info where commentary on the write explains it. GEN201 and GEN405 are regraded the same way.
/// </summary>
public static class EvidenceChecker
{
    static readonly IReadOnlyList<IEvidenceRule> Rules =
    [
        new FindingSupplyRule(),
        new LaterRecordBirthRule(),
        new LeadOnlySupportRule(),
        new UnstatedDateRule(),
        new UnstatedPlaceRule(),
        new UnstatedNameRule(),
        new UnexplainedReplacementRule(),
        new UncitedConflictRule(),
        new WeakerReplacementRule(),
        new BorrowedDeathPlaceRule(),
        new DerivedDateRule(),
        new NewSourceTitleRule(),
        new NoteYearRule(),
        new NoteOrderRule(),
        new NoteEventWordsRule(),
        new UndatedFactRule(),
        new DateInPlaceRule(),
        new SourceAccessDateRule(),
        new PartnerlessFamilyRule(),
        new UnchangedItemRule(),
        new StatedParentageRule(),
        new NewWifeSurnameRule(),
    ];

    /// <summary>
    /// The plausibility diagnostics the dry run newly introduced, regraded, with the evidence diagnostics added, by
    /// severity then code. Only the plausibility diagnostics when the dry run never applied the changeset in memory.
    /// </summary>
    public static IReadOnlyList<GedDiagnostic> Check(EvidenceRequest request)
    {
        var plausibility = request.Result.NewDiagnostics.Where(d => d.Code.StartsWith("GEN", StringComparison.Ordinal)).ToList();
        if (request.Result.Journal is not { } journal || request.Result.Applied is not { } after) return plausibility;

        var context = new EvidenceContext(request, journal, request.Result.Before ?? after, after);
        var report = new EvidenceReport();
        foreach (var rule in Rules) rule.Check(context, report);

        var replaced = report.Diagnostics.Where(d => d.Code == NewWifeSurnameRule.Code).Select(d => d.Xref).ToHashSet();
        var kept = plausibility
            .Where(d => !(d.Code == NewWifeSurnameRule.Code && replaced.Contains(d.Xref)))
            .Select(d => d.Code == SpecificityLoss.Code ? RegradeSpecificityLoss(d, journal) : d);
        return [.. kept.Concat(report.Diagnostics).OrderBy(d => d.Severity).ThenBy(d => d.Code, StringComparer.Ordinal)];
    }

    // GEN201 stays a Warning unless the write that lost specificity explains why in commentary.
    static GedDiagnostic RegradeSpecificityLoss(GedDiagnostic diagnostic, ApplyJournal journal) =>
        journal.Facts.Any(f => f.LessSpecific && f.Record == diagnostic.Xref && f.Tag == diagnostic.Tag && EvidenceContext.HasCommentary(f.Citations))
            ? diagnostic with { Severity = GedDiagnosticSeverity.Info, Message = $"{diagnostic.Message}. Commentary is given; the reviewer judges it." }
            : diagnostic;
}
