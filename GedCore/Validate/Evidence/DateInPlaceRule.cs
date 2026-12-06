namespace GedCore.Validate.Evidence;

/// <summary>GEN602: a place with a level that is all digits or reads as a GEDCOM date, such as "1900,".</summary>
internal sealed class DateInPlaceRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var write in context.Journal.Facts.Where(f => f.WrittenPlace is not null))
            if (write.WrittenPlace!.Split(',').Select(l => l.Trim()).FirstOrDefault(IsDate) is { } level)
                report.Warn("GEN602", $"{EvidenceValues.ItemLabel(write.Item)}: {write.Record} {write.Tag} place \"{write.WrittenPlace}\" holds " +
                    $"\"{level}\", a date; give the date as date and the place as place.", write.Record, write.Tag);
    }

    static bool IsDate(string level) => level.Length > 0 && (level.All(char.IsAsciiDigit) || GedDateSyntax.IsValid(level));
}
