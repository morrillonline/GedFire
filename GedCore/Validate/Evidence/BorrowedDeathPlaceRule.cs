using GedCore.Apply;

namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN561: a death place the same as the person's burial place, or as a residence or census place cited to the same
/// record page. A burial or residence place stands for the death place only when no record states it, and commentary
/// says so. Cleared by commentary.
/// </summary>
internal sealed class BorrowedDeathPlaceRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var write in context.Journal.Facts.Where(f => f.Tag == "DEAT" && f.WrittenPlace is not null))
        {
            if (context.Record(write.Record) is not { Tag: "INDI" } person) continue;
            string place = write.WrittenPlace!;
            if (BorrowedFrom(person, place, write.Citations) is { } borrowed)
                report.WarnUnlessExplained("GEN561", EvidenceContext.HasCommentary(write.Citations),
                    $"{EvidenceValues.ItemLabel(write.Item)}: {write.Record} DEAT place \"{place}\" is the place of {borrowed}; a burial or " +
                    "residence place stands for the death place only when no record states it, and commentary says so.", write.Record, "DEAT");
        }
    }

    // What the person holds at the death place: the burial, or a residence or census entry cited to the death's own page.
    static string? BorrowedFrom(GedRecord person, string place, IReadOnlyList<Citation> citations)
    {
        if (person.ChildrenByTag("BURI").Any(b => BurialMatches(EvidenceValues.PlaceOf(b), place))) return "the burial";
        return person.Children
            .FirstOrDefault(f => f.Tag is "RESI" or "CENS" && EvidenceValues.SamePlace(EvidenceValues.PlaceOf(f), place) && SharesACitedPage(f, citations))
            ?.Tag switch
        {
            "RESI" => "a residence cited to the same record page",
            "CENS" => "a census entry cited to the same record page",
            _ => null,
        };
    }

    // The burial's place, or that place without its first level (the cemetery).
    static bool BurialMatches(string? burial, string death) =>
        EvidenceValues.SamePlace(burial, death)
        || burial is not null && burial.Contains(',') && EvidenceValues.SamePlace(burial[(burial.IndexOf(',') + 1)..], death);

    static bool SharesACitedPage(GedRecord fact, IEnumerable<Citation> citations) =>
        fact.ChildrenByTag("SOUR").Any(held => EvidenceValues.Evidence(citations)
            .Any(c => c.Source == held.Value && c.Page == held.FirstChild("PAGE")?.Value));
}
