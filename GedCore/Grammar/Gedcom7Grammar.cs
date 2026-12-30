namespace GedCore.Grammar;

/// <summary>How often a structure may stand under its superstructure.</summary>
public readonly record struct Cardinality(bool Required, bool Many);

/// <summary>
/// The standard structures of GEDCOM 7, read from FamilySearch's tables. A structure type is named by its URI;
/// <see cref="Root"/> is the superstructure of the records and the header.
/// </summary>
public static class Gedcom7Grammar
{
    public const string Root = "";

    static readonly Lazy<Dictionary<(string Parent, string Tag), string>> Children = new(() =>
        Rows("substructures").ToDictionary(r => (r[0], r[1]), r => r[2]));

    static readonly Lazy<Dictionary<(string Parent, string Child), Cardinality>> Cardinalities = new(() =>
        Rows("cardinalities").ToDictionary(r => (r[0], r[1]), r => new Cardinality(r[2].StartsWith("{1", StringComparison.Ordinal), r[2].EndsWith("M}", StringComparison.Ordinal))));

    static readonly Lazy<Dictionary<string, string>> Payloads = new(() => Rows("payloads").ToDictionary(r => r[0], r => r[1]));

    static readonly Lazy<Dictionary<string, HashSet<string>>> EnumValues = new(() =>
    {
        var sets = Rows("enumerationsets").ToLookup(r => r[0], r => EnumTag(r[1]));
        return Rows("enumerations").ToDictionary(r => r[0], r => sets[r[1]].ToHashSet(StringComparer.Ordinal));
    });

    /// <summary>The type of a standard <paramref name="tag"/> under <paramref name="parent"/>, or null when GEDCOM 7 puts no such tag there.</summary>
    public static string? Child(string parent, string tag) => Children.Value.GetValueOrDefault((parent, tag));

    public static Cardinality CardinalityOf(string parent, string child) =>
        Cardinalities.Value.TryGetValue((parent, child), out var cardinality) ? cardinality : new Cardinality(false, true);

    public static IEnumerable<string> RequiredTags(string parent) =>
        Children.Value.Where(c => c.Key.Parent == parent && CardinalityOf(parent, c.Value).Required).Select(c => c.Key.Tag);

    /// <summary>The table's name for the payload the type takes; "" for none.</summary>
    public static string PayloadOf(string type) => Payloads.Value.GetValueOrDefault(type, "");

    public static IReadOnlySet<string> EnumValuesOf(string type) =>
        EnumValues.Value.GetValueOrDefault(type) ?? [];

    static string EnumTag(string uri)
    {
        string name = uri[(uri.LastIndexOf('/') + 1)..];
        foreach (string prefix in new[] { "enum-", "ADOP-", "INDI-", "FAM-" })
            if (name.StartsWith(prefix, StringComparison.Ordinal)) name = name[prefix.Length..];
        return name;
    }

    static IEnumerable<string[]> Rows(string table)
    {
        using var stream = typeof(Gedcom7Grammar).Assembly.GetManifestResourceStream($"GedCore.Resources.gedcom7.{table}.tsv")
            ?? throw new InvalidOperationException($"the GEDCOM 7 table {table} is missing from the build");
        using var reader = new StreamReader(stream);
        reader.ReadLine();
        while (reader.ReadLine() is { } line)
            if (line.Length > 0) yield return line.Split('\t');
    }
}
