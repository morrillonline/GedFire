using GedCore.Drafting;

namespace GedCore.Import;

/// <summary>
/// Whether a source fact is the master's fact: the same tag saying the same thing. Payload, date, place and type must
/// each agree (absent on both sides, or equal once spelling noise is ignored); an event's "Y" says no more than nothing.
/// </summary>
internal static class FactAgreement
{
    public static bool Agree(GedRecord master, GedRecord source) =>
        master.Tag == source.Tag
        && SamePayload(master, source)
        && Same(Detail(master, "DATE"), Detail(source, "DATE"), Specificity.SameDate)
        && Same(Detail(master, "PLAC"), Detail(source, "PLAC"), Specificity.SamePlace)
        && Same(Detail(master, "TYPE"), Detail(source, "TYPE"), SameText);

    /// <summary>Both facts are dated, and on the same date.</summary>
    public static bool SameDate(GedRecord master, GedRecord source) =>
        Detail(master, "DATE") is { } a && Detail(source, "DATE") is { } b && Specificity.SameDate(a, b);

    /// <summary>The fact as one line: its payload, date and place.</summary>
    public static string Describe(GedRecord fact) =>
        string.Join(", ", new[] { Payload(fact), Detail(fact, "DATE"), Detail(fact, "PLAC") }.Where(v => !string.IsNullOrEmpty(v)));

    static bool SamePayload(GedRecord master, GedRecord source) => master.Tag == "NAME"
        ? Specificity.SameName(master.FullValue(), source.FullValue())
        : SameText(Payload(master), Payload(source));

    static string Payload(GedRecord fact)
    {
        string payload = fact.FullValue().Trim();
        return payload == "Y" ? "" : payload;
    }

    static string? Detail(GedRecord fact, string tag) =>
        fact.FirstChild(tag)?.FullValue().Trim() is { Length: > 0 } value ? value : null;

    static bool Same(string? a, string? b, Func<string, string, bool> equal) =>
        a is null || b is null ? a is null && b is null : equal(a, b);

    static bool SameText(string a, string b) =>
        string.Equals(string.Join(' ', a.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)),
                      string.Join(' ', b.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)),
                      StringComparison.OrdinalIgnoreCase);
}
