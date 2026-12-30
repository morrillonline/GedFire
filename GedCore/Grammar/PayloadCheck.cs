using System.Text.RegularExpressions;

namespace GedCore.Grammar;

/// <summary>Whether a value is a payload the structure type takes.</summary>
public static partial class PayloadCheck
{
    const string PointerPrefix = "@<https://gedcom.io/terms/v7/record-";

    [GeneratedRegex(@"^\d{1,2}:\d\d(:\d\d(\.\d+)?)?Z?$")]
    private static partial Regex Time();

    [GeneratedRegex(@"^[NS]\d+(\.\d+)?$")]
    private static partial Regex Latitude();

    [GeneratedRegex(@"^[EW]\d+(\.\d+)?$")]
    private static partial Regex Longitude();

    [GeneratedRegex(@"^\d{1,2} [A-Z]{3,4} \d{1,4}( BCE)?$")]
    private static partial Regex ExactDate();

    /// <summary>The record tag the type points to, or null for a type that is not a pointer.</summary>
    public static string? PointerTarget(string type)
    {
        string payload = Gedcom7Grammar.PayloadOf(type);
        return payload.StartsWith(PointerPrefix, StringComparison.Ordinal) ? payload[PointerPrefix.Length..^2] : null;
    }

    /// <summary>True for a type whose payload is free text, which may run over several lines.</summary>
    public static bool IsText(string type) => Gedcom7Grammar.PayloadOf(type).EndsWith("#string", StringComparison.Ordinal);

    /// <summary>Why <paramref name="value"/> is not a payload of the type, or null when it is. Pointers are the caller's to check.</summary>
    public static string? Fault(string type, string value)
    {
        string payload = Gedcom7Grammar.PayloadOf(type);
        string name = payload[(payload.LastIndexOfAny(['/', '#']) + 1)..];
        if (payload.Length == 0) return value.Length == 0 ? null : "takes no value";
        if (payload == "Y|<NULL>") return value is "" or "Y" ? null : "takes \"Y\" or no value";
        if (PointerTarget(type) is not null || value.Length == 0) return null;

        bool valid = payload switch
        {
            _ when payload.EndsWith("type-Enum", StringComparison.Ordinal) => IsEnum(type, value),
            _ when payload.EndsWith("type-List#Enum", StringComparison.Ordinal) => value.Split(',').All(v => IsEnum(type, v.Trim())),
            _ when payload.EndsWith("#nonNegativeInteger", StringComparison.Ordinal) => value.All(char.IsAsciiDigit),
            _ when payload.EndsWith("type-Date#exact", StringComparison.Ordinal) => ExactDate().IsMatch(value),
            _ when payload.EndsWith("type-Date#period", StringComparison.Ordinal) =>
                (value.StartsWith("FROM ", StringComparison.Ordinal) || value.StartsWith("TO ", StringComparison.Ordinal)) && GedDateSyntax.IsValid(value),
            _ when payload.EndsWith("type-Date", StringComparison.Ordinal) => GedDateSyntax.IsValid(value),
            _ when payload.EndsWith("type-Time", StringComparison.Ordinal) => Time().IsMatch(value),
            _ when payload.EndsWith("type-Latitude", StringComparison.Ordinal) => Latitude().IsMatch(value),
            _ when payload.EndsWith("type-Longitude", StringComparison.Ordinal) => Longitude().IsMatch(value),
            _ => true,
        };
        if (valid) return null;
        var values = Gedcom7Grammar.EnumValuesOf(type);
        return values.Count > 0 ? $"takes one of {string.Join(", ", values)}" : $"is not a valid {name}";
    }

    static bool IsEnum(string type, string value) => value.StartsWith('_') || Gedcom7Grammar.EnumValuesOf(type).Contains(value);
}
