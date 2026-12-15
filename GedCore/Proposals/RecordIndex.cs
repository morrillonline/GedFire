using System.Text.Json;

namespace GedCore.Proposals;

/// <summary>
/// The records a proposal cites, numbered R1, R2 … in the order first cited, so each is listed once with its extract
/// however many changesets cite it.
/// </summary>
internal sealed class RecordIndex
{
    readonly Dictionary<string, (int Number, JsonElement? Row)> _byId = new(StringComparer.Ordinal);

    /// <summary>The record's number, giving it the next one when first cited; <paramref name="row"/> is its findings-table row.</summary>
    public string Ref(string id, JsonElement? row)
    {
        if (!_byId.TryGetValue(id, out var held)) _byId[id] = held = (_byId.Count + 1, row);
        else if (held.Row is null && row is not null) _byId[id] = held with { Row = row };
        return $"R{held.Number}";
    }

    public IEnumerable<(string Ref, string Id, JsonElement? Row)> All =>
        _byId.OrderBy(r => r.Value.Number).Select(r => ($"R{r.Value.Number}", r.Key, r.Value.Row));

    public bool IsEmpty => _byId.Count == 0;
}
