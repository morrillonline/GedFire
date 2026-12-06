using System.Text.Json;

namespace GedCore.Validate.Evidence;

/// <summary>One claim of the changeset's findings table, with the id of the finding that makes it.</summary>
internal sealed record TableClaim(string Finding, string? Record, string? Fact, string? Date, string? Place);

/// <summary>The changeset's findings table: which item each finding was drafted into, and the claims each makes.</summary>
internal sealed class FindingsTable
{
    public Dictionary<string, int?> ItemOf { get; } = new(StringComparer.Ordinal);
    public List<TableClaim> Claims { get; } = [];

    public static FindingsTable Read(string changesetJson)
    {
        var table = new FindingsTable();
        using var json = JsonDocument.Parse(changesetJson);
        if (!json.RootElement.TryGetProperty("findings", out var findings) || findings.ValueKind != JsonValueKind.Array) return table;
        foreach (var finding in findings.EnumerateArray())
        {
            if (Text(finding, "id") is not { } id) continue;
            table.ItemOf[id] = finding.TryGetProperty("item", out var item) && item.TryGetInt32(out int number) ? number : null;
            if (!finding.TryGetProperty("claims", out var claims) || claims.ValueKind != JsonValueKind.Array) continue;
            foreach (var claim in claims.EnumerateArray())
                table.Claims.Add(new TableClaim(id, Text(claim, "record"), Text(claim, "fact"), Text(claim, "date"), Text(claim, "place")));
        }
        return table;
    }

    static string? Text(JsonElement node, string name) =>
        node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
