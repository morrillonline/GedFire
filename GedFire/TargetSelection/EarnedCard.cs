using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace GedFire.TargetSelection;

/// <summary>
/// A card a changeset earns by what it wrote, drawn or not: its key in select_targets' format, its class and subject,
/// its price, and the fact, note or link that earns it. A New child card names the family the child joined.
/// </summary>
public sealed partial record EarnedCard(string CardKey, string Class, string Xref, int Points, string Wrote)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Family { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Gap { get; init; }

    /// <summary>This card with each xref <paramref name="names"/> lists written as the name it gives, such as a minted xref as its placeholder token.</summary>
    public EarnedCard Renamed(IReadOnlyDictionary<string, string> names)
    {
        string Rename(string text) => XrefToken().Replace(text, m => names.GetValueOrDefault(m.Value, m.Value));
        return this with
        {
            CardKey = Rename(CardKey), Xref = Rename(Xref), Wrote = Rename(Wrote), Family = Family is null ? null : Rename(Family),
        };
    }

    [GeneratedRegex("@[^@\\s]+@")]
    private static partial Regex XrefToken();
}
