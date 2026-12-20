using GedCore.Apply;

namespace GedCore.Contract;

/// <summary>What a fact tag carries in the changeset dialect, fixed by its GEDCOM 7 payload.</summary>
public enum FactPayload
{
    /// <summary>An event whose payload is only Y or empty (BIRT, DEAT, CENS…): it takes date and place, or Y alone.</summary>
    Event,

    /// <summary>A text payload with no date or place (NAME, SEX): it takes value.</summary>
    Text,

    /// <summary>A text payload that is also dated and placed (OCCU, RESI, EVEN…): it takes value, date and place.</summary>
    Described,
}

public static class FactPayloads
{
    /// <summary>An event's payload when it is known to have happened and nothing dates or places it.</summary>
    public const string Occurred = "Y";

    static readonly HashSet<string> Text = ["NAME", "SEX"];

    static readonly HashSet<string> Described =
        ["CAST", "DSCR", "EDUC", "IDNO", "NATI", "NCHI", "NMR", "OCCU", "PROP", "RELI", "RESI", "SSN", "TITL", "FACT", "EVEN"];

    /// <summary>The payload of a tag createOrUpdateVital lists; null for any other tag, such as an extension.</summary>
    public static FactPayload? Of(string? tag)
    {
        if (tag is null || !CreateOrUpdateVitalOp.Facts.Contains(tag)) return null;
        if (Text.Contains(tag)) return FactPayload.Text;
        return Described.Contains(tag) ? FactPayload.Described : FactPayload.Event;
    }

    /// <summary>Whether <paramref name="value"/> is an event's <see cref="Occurred"/> payload.</summary>
    public static bool IsOccurrence(string? tag, string? value) => value == Occurred && Of(tag) == FactPayload.Event;

    /// <summary>Whether a text value is really a date put in the wrong field. A bare number is a count or an identifier (NCHI, SSN, IDNO), never a date.</summary>
    public static bool LooksLikeMisplacedDate(string tag, string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.Trim().All(char.IsAsciiDigit) && GedDateSyntax.IsValid(value);
}
