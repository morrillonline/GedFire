namespace GedCore.Proposals;

/// <summary>
/// The words an entry uses for a fact, as a compiled genealogy abbreviates them in a list ("b.", "d.", "m."), and a fact's
/// date and place as the family page prints them there ("in Salem, Mass., 14 Feb. 1789").
/// </summary>
internal static class EntryText
{
    static readonly Dictionary<string, string> Abbreviations = new(StringComparer.Ordinal)
    {
        ["BIRT"] = "b.", ["CHR"] = "bp.", ["BAPM"] = "bp.", ["DEAT"] = "d.", ["BURI"] = "bur.", ["MARR"] = "m.", ["DIV"] = "div.",
        ["RESI"] = "res.", ["CENS"] = "census",
    };

    static readonly HashSet<string> SingleValued = new(StringComparer.Ordinal) { "BIRT", "CHR", "DEAT", "BURI", "CREM", "NAME", "SEX" };

    /// <summary>A fact a person has once, which an entry states in its opening run and a changeset pairs by tag alone.</summary>
    public static bool IsSingleValued(string? tag) => tag is not null && SingleValued.Contains(tag);

    public static string Label(string? tag)
    {
        if (tag is null) return "";
        return Abbreviations.GetValueOrDefault(tag) ?? (FactLabel.All.TryGetValue(tag, out string? word) ? word : tag.ToLowerInvariant());
    }

    /// <summary>"in Place, date" for an event; "value (date, place)" for an attribute.</summary>
    public static string Fact(string? date, string? place, string? value)
    {
        if (string.IsNullOrEmpty(value)) return RegisterProse.Event(date ?? "", place ?? "", ProseForm.List);
        var detail = new[] { RegisterProse.Date(date ?? "", ProseForm.List), RegisterProse.PlaceAbbr(place ?? "") }.Where(part => part.Length > 0).ToList();
        return detail.Count > 0 ? $"{value} ({string.Join(", ", detail)})" : value;
    }

    /// <summary>The text on one line, cut to <paramref name="length"/> characters with an ellipsis.</summary>
    public static string Shorten(string? text, int length)
    {
        string flat = OneLine(text);
        return flat.Length > length ? flat[..(length - 1)] + "…" : flat;
    }

    public static string OneLine(string? text) =>
        string.Join(' ', (text ?? "").Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The text as one cell of a markdown table.</summary>
    public static string Cell(string? text) => OneLine(text).Replace("|", "\\|");
}
