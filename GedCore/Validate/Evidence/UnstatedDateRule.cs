using System.Text.RegularExpressions;

namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN531: a plain date (YYYY, MON YYYY or D MON YYYY) whose year, month or day no cited text states, as a word or in a
/// numeric date such as 6/26/1945. A cited source's title states the year too, as a census's collection title is the
/// only place its year appears; it never states the month or day. Qualified dates are DerivedDateRule's. Cleared by commentary.
/// </summary>
internal sealed partial class UnstatedDateRule : IEvidenceRule
{
    static readonly string[] Months = ["JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"];

    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var write in context.Journal.Facts.Where(f => f.WrittenDate is not null))
        {
            if (PlainDate().Match(write.WrittenDate!.ToUpperInvariant()) is not { Success: true } date) continue;
            var text = context.TextOf(write.Citations);
            if (text.IsEmpty) continue;

            int year = int.Parse(date.Groups["year"].Value);
            int month = date.Groups["month"].Success ? Array.IndexOf(Months, date.Groups["month"].Value) + 1 : 0;
            string? missing =
                !text.HasYear(year) && !context.TitlesOf(write.Citations).HasYear(year) ? "year"
                : month > 0 && !text.HasMonth(month, year) ? "month"
                : date.Groups["day"].Success && !text.HasDay(int.Parse(date.Groups["day"].Value), year) ? "day"
                : null;
            if (missing is not null)
                report.WarnUnlessExplained("GEN531", EvidenceContext.HasCommentary(write.Citations),
                    $"{EvidenceValues.ItemLabel(write.Item)}: {write.Record} {write.Tag} date {write.WrittenDate}: the {missing} is stated in no cited text.",
                    write.Record, write.Tag);
        }
    }

    [GeneratedRegex(@"^(?:(?<day>\d{1,2}) )?(?:(?<month>JAN|FEB|MAR|APR|MAY|JUN|JUL|AUG|SEP|OCT|NOV|DEC) )?(?<year>\d{3,4})$")]
    private static partial Regex PlainDate();
}
