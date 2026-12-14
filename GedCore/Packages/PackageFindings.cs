using System.Text.Json;

namespace GedCore.Packages;

/// <summary>
/// A changeset's findings table, read for the texts each finding's citations quote: each text of the extract graded at a
/// QUAY, or the whole extract for an entry that states no grades.
/// </summary>
internal sealed class PackageFindings
{
    readonly Dictionary<string, (string Extract, List<(int Quay, string Text)> Grades)> _entries = new(StringComparer.Ordinal);

    public static PackageFindings Read(JsonElement root)
    {
        var findings = new PackageFindings();
        if (root.TryGetProperty("findings", out var table) && table.ValueKind == JsonValueKind.Array)
            foreach (var entry in table.EnumerateArray())
                if (Text(entry, "id") is { } id && Text(entry, "extract") is { } extract)
                    findings._entries.TryAdd(id, (extract, Grades(entry, extract)));
        return findings;
    }

    /// <summary>The texts a citation drafted from <paramref name="ids"/> at <paramref name="quay"/> quotes; null when it names none of the table's findings.</summary>
    public IReadOnlyList<string?>? Quoted(IReadOnlyList<string> ids, int? quay)
    {
        var known = ids.Where(_entries.ContainsKey).Select(id => _entries[id]).ToList();
        if (known.Count == 0) return null;
        return [.. known.SelectMany(e => e.Grades.Where(g => g.Quay == quay).Select(g => g.Text).DefaultIfEmpty(e.Extract)).Distinct()];
    }

    static List<(int Quay, string Text)> Grades(JsonElement entry, string extract)
    {
        if (!entry.TryGetProperty("grades", out var grades) || grades.ValueKind != JsonValueKind.Array) return [];
        return [.. grades.EnumerateArray()
            .Where(g => g.ValueKind == JsonValueKind.Object && g.TryGetProperty("quay", out var q) && q.TryGetInt32(out _))
            .Select(g => (g.GetProperty("quay").GetInt32(), Text(g, "excerpt") ?? extract))];
    }

    static string? Text(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
