using System.Text.Json;
using System.Text.Json.Nodes;

namespace GedCore.Drafting;

// A search as it was run, on a dead end (which found nothing) or on a finding (whose search found its record).
public sealed partial class DraftFindingReader
{
    const int DeadEndHits = 0;
    const int FoundHits = 1;

    /// <summary>Reads the search that found a finding's record, at <paramref name="path"/>; it returned at least one result.</summary>
    public static (DraftSearch? Search, IReadOnlyList<string> Errors) ReadFoundSearch(JsonElement search, string path)
    {
        var reader = new DraftFindingReader();
        return (reader.ReadSearch(search, path, FoundHits), reader._errors);
    }

    static JsonObject AsGiven(JsonElement search) => JsonNode.Parse(search.GetRawText())!.AsObject();

    DraftSearch? ReadSearch(JsonElement search, string path, int minHits)
    {
        if (!IsObject(search, path, "query", "filters", "hits", "coverage", "spellings")) return null;
        int before = _errors.Count;
        string? query = Text(search, "query", path, required: true);
        if (!search.TryGetProperty("filters", out var filters) || filters.ValueKind == JsonValueKind.Null)
            _errors.Add($"{path}.filters is required: each filter as set, or an empty array when none was.");
        var filterList = ReadStrings(search, "filters", path);
        var spellings = ReadStrings(search, "spellings", path);
        if (spellings.Count == 0 && _errors.Count == before)
            _errors.Add($"{path}.spellings must list every spelling of the name searched, at least one.");
        int? hits = Integer(search, "hits", path, minHits, int.MaxValue, minHits == DeadEndHits
            ? "the results the search returned, 0 or more"
            : "the results the search returned, at least 1, since it found this finding's record");
        var coverage = ReadCoverage(Child(search, "coverage", path), $"{path}.coverage");

        if (_errors.Count > before || query is null || hits is null || coverage is null) return null;
        return new DraftSearch(query, filterList, hits.Value, coverage, spellings);
    }

    DraftCoverage? ReadCoverage(JsonElement? el, string path)
    {
        if (el is not { } coverage || !IsObject(coverage, path, "place", "from", "to")) return null;
        string? place = Text(coverage, "place", path, required: true);
        int? from = Integer(coverage, "from", path, 1, 9999, "the first year searched");
        int? to = Integer(coverage, "to", path, 1, 9999, "the last year searched");
        if (from > to) _errors.Add($"{path}.from {from} is after to {to}.");
        return place is null || from is null || to is null || from > to ? null : new DraftCoverage(place, from.Value, to.Value);
    }

    int? Integer(JsonElement el, string name, string path, int min, int max, string meaning)
    {
        if (el.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out int number) && number >= min && number <= max)
            return number;
        _errors.Add($"{path}.{name} is required: an integer, {meaning}.");
        return null;
    }
}
