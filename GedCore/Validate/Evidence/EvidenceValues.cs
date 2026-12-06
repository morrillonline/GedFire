using GedCore.Apply;
using GedCore.Drafting;

namespace GedCore.Validate.Evidence;

/// <summary>Reads facts, dates and places as the evidence rules compare them.</summary>
internal static class EvidenceValues
{
    static readonly HashSet<string> PersonSingleValued = new(StringComparer.Ordinal) { "BIRT", "CHR", "DEAT", "BURI", "CREM" };

    /// <summary>BIRT, CHR, DEAT, BURI and CREM on a person, and MARR on a family.</summary>
    public static bool IsSingleValued(GedRecord record, string tag) =>
        record.Tag == "FAM" ? tag == "MARR" : PersonSingleValued.Contains(tag);

    public static string? DateOf(GedRecord fact) => fact.FirstChild("DATE")?.Value is { Length: > 0 } date ? date : null;

    public static string? PlaceOf(GedRecord fact) => fact.FirstChild("PLAC")?.Value is { Length: > 0 } place ? place : null;

    /// <summary>The QUAY of a held citation; null when it has none.</summary>
    public static int? QuayOf(GedRecord citation) => int.TryParse(citation.FirstChild("QUAY")?.Value, out int quay) ? quay : null;

    public static bool IsEvidenceCitation(GedRecord citation) => citation.Tag == "SOUR" && citation.Value != GedRecord.VoidPointer;

    public static string NameOf(GedRecord? person) => person?.FirstChild("NAME")?.FullValue() ?? "";

    /// <summary>Two dates that cannot both be true: plain dates that disagree, or a bound that excludes the other's date.</summary>
    public static bool DatesContradict(string? a, string? b) => a is not null && b is not null && !Specificity.Consistent(a, b);

    /// <summary>Two places neither of which names the other's jurisdictions: "Maine" fits "Belmont, Maine"; "Lewiston, Maine" does not fit "Gorham, Maine".</summary>
    public static bool PlacesContradict(string? a, string? b) =>
        a is not null && b is not null && !Specificity.PlaceSupersedes(a, b) && !Specificity.PlaceSupersedes(b, a);

    public static bool SamePlace(string? a, string? b) => a is not null && b is not null && Specificity.SamePlace(a, b);

    /// <summary>The latest year a date allows; null when it has no upper end.</summary>
    public static int? LatestYear(string? date) => GedDate.ParseValue(date) switch
    {
        null => null,
        { Kind: GedDateKind.After } => null,
        { Kind: GedDateKind.Between or GedDateKind.Period, ToYear: not 0 and var to } => to,
        { Kind: GedDateKind.Between or GedDateKind.Period } => null,
        { FromYear: not 0 and var from } => from,
        _ => null,
    };

    /// <summary>The earliest year a date allows; null when it has no lower end.</summary>
    public static int? EarliestYear(string? date) => GedDate.ParseValue(date) switch
    {
        null => null,
        { Kind: GedDateKind.Before } => null,
        { FromYear: not 0 and var from } => from,
        _ => null,
    };

    public static bool StartsWithAny(string? date, params string[] qualifiers) =>
        date is not null && qualifiers.Contains(date.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToUpperInvariant());

    public static string ItemLabel(int item) => $"item {item}";

    /// <summary>The highest QUAY among citations; null when none is graded.</summary>
    public static int? HighestQuay(IEnumerable<int?> quays) => quays.OfType<int>().Select(q => (int?)q).Max();

    public static IEnumerable<Citation> Evidence(IEnumerable<Citation> citations) => citations.Where(EvidenceContext.IsEvidence);
}
