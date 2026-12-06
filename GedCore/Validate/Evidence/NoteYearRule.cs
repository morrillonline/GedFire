using System.Globalization;

namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN591: a year a note states that none of its citations' text states and that is not the year of a cited fact
/// (QUAY 1 or better) of the note's person or family or a close relative. A Warning, because historical context, such
/// as the war of 1812, can be right.
/// </summary>
internal sealed class NoteYearRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var note in context.Notes)
        {
            var text = context.TextOf(note.Op.Citations);
            var held = HeldYears(context, note.Record);
            var unstated = Years(note.Op.Text).Where(y => !text.HasYear(y) && !held.Contains(y)).Distinct().ToList();
            if (unstated.Count > 0)
                report.Warn("GEN591", $"{EvidenceValues.ItemLabel(note.Item)}: {note.Record} note: " +
                    $"{string.Join(", ", unstated)} is stated in no cited text and is the year of no cited fact of the person or a close relative.",
                    note.Record, "NOTE");
        }
    }

    /// <summary>The years 1000 to 2099 a text names as whole words; a decade such as 1880s is not one.</summary>
    public static IEnumerable<int> Years(string text) =>
        CitedText.Words(text).Where(w => w.Length == 4 && w.All(char.IsAsciiDigit))
            .Select(w => int.Parse(w, CultureInfo.InvariantCulture)).Where(y => y is >= 1000 and <= 2099);

    // The years of the cited facts of the record, its family members, and their families.
    static HashSet<int> HeldYears(EvidenceContext context, string xref)
    {
        var years = new HashSet<int>();
        foreach (var record in Circle(context, xref))
            foreach (var fact in record.Children.Where(f => EvidenceValues.DateOf(f) is not null
                         && f.ChildrenByTag("SOUR").Any(s => EvidenceValues.IsEvidenceCitation(s) && EvidenceValues.QuayOf(s) >= 1)))
                if (GedDate.ParseValue(EvidenceValues.DateOf(fact)) is { } date)
                    foreach (int year in new[] { date.FromYear, date.ToYear }.Where(y => y != 0)) years.Add(year);
        return years;
    }

    static IEnumerable<GedRecord> Circle(EvidenceContext context, string xref)
    {
        if (context.Record(xref) is not { } record) return [];
        var families = record.Tag == "FAM"
            ? [record]
            : record.Children.Where(c => c.Tag is "FAMS" or "FAMC").Select(c => context.Record(c.Value)).OfType<GedRecord>().ToList();
        var members = families.SelectMany(f => f.Children.Where(c => c.Tag is "HUSB" or "WIFE" or "CHIL"))
            .Select(c => context.Record(c.Value)).OfType<GedRecord>();
        return new[] { record }.Concat(families).Concat(members).Distinct();
    }
}
