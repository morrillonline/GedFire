using System.Text.Json;

namespace GedCore.Drafting;

// A dead end records a search that found nothing, so it holds the search and the results page's words, and no claim.
public sealed partial class DraftFindingReader
{
    static readonly string[] DeadEndFields = ["id", "purpose", "target", "source", "extract", "search"];
    static readonly string[] ClaimFields = ["facts", "relations", "people", "existingPeople", "notes"];

    /// <summary>Whether <paramref name="draft"/> declares purpose dead-end, however the rest of it reads.</summary>
    public static bool IsDeadEnd(JsonElement draft) =>
        draft.ValueKind == JsonValueKind.Object && draft.TryGetProperty("purpose", out var purpose)
        && purpose.ValueKind == JsonValueKind.String
        && string.Equals(purpose.GetString()?.Trim(), DraftFinding.DeadEndPurpose, StringComparison.OrdinalIgnoreCase);

    DraftFinding? ReadDeadEnd(JsonElement el, string path)
    {
        int before = _errors.Count;
        foreach (string claim in ClaimFields.Where(name => el.TryGetProperty(name, out _)))
            _errors.Add($"{path}.{claim} does not belong in a dead end: a search that found nothing asserts nothing, not even an empty {claim}.");
        foreach (string other in el.EnumerateObject().Select(p => p.Name).Where(n => !DeadEndFields.Contains(n) && !ClaimFields.Contains(n)))
            _errors.Add($"{path}.{other} is not a field of a dead end; its fields are {string.Join(", ", DeadEndFields)}.");

        string? id = Text(el, "id", path, required: true);
        string? extract = Text(el, "extract", path, required: true);
        var source = ReadDeadEndSource(Child(el, "source", path), $"{path}.source");
        var target = Child(el, "target", path) is { } t && IsObject(t, $"{path}.target", "xref", "card") ? ReadTarget(t, $"{path}.target") : null;
        var search = ReadSearch(Child(el, "search", path), $"{path}.search");

        if (_errors.Count > before || id is null || extract is null || source is null || target is null || search is null) return null;
        return new DraftFinding(id, source, extract, target, []) { Purpose = DraftFinding.DeadEndPurpose, Search = search };
    }

    // The source searched: the collection and its classes, where the search was run, and when.
    DraftSource? ReadDeadEndSource(JsonElement? el, string path)
    {
        if (el is not { } source || !IsObject(source, path, "name", "class", "information", "locator", "accessed")) return null;
        int before = _errors.Count;
        Text(source, "accessed", path, required: true);
        if (!source.TryGetProperty("locator", out var locator) || locator.ValueKind == JsonValueKind.Null)
            _errors.Add($"{path}.locator is required: the search's URL or the collection's place.");
        var read = ReadSource(source, path);
        return _errors.Count > before ? null : read;
    }

    DraftSearch? ReadSearch(JsonElement? el, string path)
    {
        if (el is not { } search || !IsObject(search, path, "query", "filters", "hits", "coverage", "spellings")) return null;
        int before = _errors.Count;
        string? query = Text(search, "query", path, required: true);
        if (!search.TryGetProperty("filters", out var filters) || filters.ValueKind == JsonValueKind.Null)
            _errors.Add($"{path}.filters is required: each filter as set, or an empty array when none was.");
        var filterList = ReadStrings(search, "filters", path);
        var spellings = ReadStrings(search, "spellings", path);
        if (spellings.Count == 0 && _errors.Count == before)
            _errors.Add($"{path}.spellings must list every spelling of the name searched, at least one.");
        int? hits = Integer(search, "hits", path, 0, int.MaxValue, "the results the search returned, 0 or more");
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
