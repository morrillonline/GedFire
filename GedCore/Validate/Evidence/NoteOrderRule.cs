using System.Text.RegularExpressions;

namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN592: a biography note out of order. Of the sentences that name a year, one whose first year is earlier than the
/// first year of a sentence before it breaks the life's order.
/// </summary>
internal sealed partial class NoteOrderRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var note in context.Notes.Where(n => n.Op.Purpose == "biography"))
        {
            int latest = int.MinValue;
            foreach (int first in SentenceEnd().Split(note.Op.Text).Select(s => NoteYearRule.Years(s).DefaultIfEmpty(0).First()).Where(y => y != 0))
            {
                if (first < latest)
                {
                    report.Warn("GEN592", $"{EvidenceValues.ItemLabel(note.Item)}: {note.Record} biography note: a sentence about {first} follows one " +
                        $"about {latest}; tell the life in order.", note.Record, "NOTE");
                    break;
                }
                latest = first;
            }
        }
    }

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceEnd();
}
