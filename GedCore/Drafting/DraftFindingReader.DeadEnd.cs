using System.Text.Json;

namespace GedCore.Drafting;

// A dead end records a search that found nothing, so it holds the search and the results page's words, and no claim.
public sealed partial class DraftFindingReader
{
    static readonly string[] DeadEndFields = ["id", "purpose", "target", "source", "extract", "search"];
    static readonly string[] ClaimFields = ["facts", "relations", "corrections", "people", "existingPeople", "notes"];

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
        var given = Child(el, "search", path);
        var search = given is { } searched ? ReadSearch(searched, $"{path}.search", DeadEndHits) : null;

        if (_errors.Count > before || id is null || extract is null || source is null || target is null || search is null) return null;
        return new DraftFinding(id, source, extract, target, [])
        {
            Purpose = DraftFinding.DeadEndPurpose, Search = search, SearchJson = AsGiven(given!.Value),
        };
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
}
