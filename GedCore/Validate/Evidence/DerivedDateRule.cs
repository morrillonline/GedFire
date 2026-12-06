using System.Text.RegularExpressions;
using GedCore.Apply;

namespace GedCore.Validate.Evidence;

/// <summary>
/// Derived dates. GEN571: a CAL or EST date graded above QUAY 1 or written without its reasoning in commentary.
/// GEN572: a birth year worked out from an age a cited record states, written as though stated. GEN573: an ABT, BEF,
/// AFT, BET or FROM date none of whose years a cited text states (cleared by commentary).
/// </summary>
internal sealed partial class DerivedDateRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var write in context.Journal.Facts.Where(f => f.WrittenDate is not null))
        {
            string date = write.WrittenDate!.ToUpperInvariant();
            string at = $"{EvidenceValues.ItemLabel(write.Item)}: {write.Record} {write.Tag} {date}";
            var evidence = EvidenceValues.Evidence(write.Citations).ToList();
            var text = context.TextOf(evidence);

            if (EvidenceValues.StartsWithAny(date, "CAL", "EST")
                && (evidence.Any(c => c.Quay > 1) || !EvidenceContext.HasCommentary(write.Citations)))
                report.Warn("GEN571", $"{at}: a derived date is graded at most QUAY 1, with its reasoning in commentary.", write.Record, write.Tag);

            if (write.Tag == "BIRT" && !EvidenceValues.StartsWithAny(date, "CAL") && FromStatedAge(context, write, evidence)
                && GedDate.ParseValue(date)?.FromYear is { } year and not 0 && !text.HasYear(year))
                report.Warn("GEN572", $"{at}: a birth year from a stated age is written as CAL, at QUAY 1, with the reasoning in commentary.",
                    write.Record, write.Tag);

            if (EvidenceValues.StartsWithAny(date, "ABT", "BEF", "AFT", "BET", "FROM") && !text.IsEmpty
                && !Years().Matches(date).Any(m => text.HasYear(int.Parse(m.Value))))
                report.WarnUnlessExplained("GEN573", EvidenceContext.HasCommentary(write.Citations),
                    $"{at}: no year of the date is stated in any cited text.", write.Record, write.Tag);
        }
    }

    // A cited record gives this person an age and no birth year.
    static bool FromStatedAge(EvidenceContext context, JournaledFact write, IEnumerable<Citation> evidence) =>
        evidence.SelectMany(context.SourceFindings).Select(f => f.Record).OfType<FindingRecord>()
            .SelectMany(r => r.Persons).Any(p => p.Xref == write.Record && p.HasAge && !p.HasBirthYear);

    [GeneratedRegex(@"\b\d{3,4}\b")]
    private static partial Regex Years();
}
