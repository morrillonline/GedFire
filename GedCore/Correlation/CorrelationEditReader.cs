using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Apply;
using GedCore.Drafting;

namespace GedCore.Correlation;

/// <summary>
/// Strict reader for a correlation edit, <c>{"entries": [...]}</c>: one entry per finding by id. Every fault is named by
/// its path, and an unknown key, a malformed value or an entry still marked draft faults the whole edit, so nothing is
/// read or written until the edit is clean.
/// </summary>
public sealed class CorrelationEditReader
{
    public static readonly IReadOnlyList<string> MatchKeys =
        ["id", "draft", "todos", "verdict", "reason", "argument", "argumentEdits", "target", "source", "extract", "search", "factEdits", "facts",
         "relations", "bind", "rename", "drop", "people", "notDuplicateOf", "settleGaps", "openGaps"];

    public static readonly IReadOnlyList<string> UnmatchedKeys = ["id", "draft", "todos", "verdict", "reason"];

    public static readonly IReadOnlyList<string> FactEditKeys = [.. EditFields.Fact.Keys];

    public static readonly IReadOnlyList<string> SourceEditKeys = [.. EditFields.Source.Keys];

    public static readonly IReadOnlyList<string> ArgumentEditKeys = ArgumentEditsReader.Keys;

    readonly List<string> _errors = [];

    public static (IReadOnlyList<CorrelationEntry> Entries, IReadOnlyList<string> Errors) Read(JsonElement edits)
    {
        var reader = new CorrelationEditReader();
        var entries = reader.ReadAll(edits);
        return (reader._errors.Count == 0 ? entries : [], reader._errors);
    }

    List<CorrelationEntry> ReadAll(JsonElement edits)
    {
        var entries = new List<CorrelationEntry>();
        if (edits.ValueKind != JsonValueKind.Object)
        {
            _errors.Add("the edits must be an object {\"entries\": [...]}.");
            return entries;
        }
        foreach (var key in edits.EnumerateObject().Where(p => p.Name != "entries"))
            _errors.Add($"{key.Name} is not a recognized field; the edits hold only entries.");
        if (!edits.TryGetProperty("entries", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0)
        {
            _errors.Add("entries must be a non-empty array, one entry per finding.");
            return entries;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        int index = 0;
        foreach (var element in list.EnumerateArray())
        {
            string path = $"entries[{index++}]";
            if (ReadEntry(element, path) is not { } entry) continue;
            if (!seen.Add(entry.Id)) _errors.Add($"{path}.id {entry.Id} appears in more than one entry.");
            entries.Add(entry);
        }
        return entries;
    }

    CorrelationEntry? ReadEntry(JsonElement el, string path)
    {
        if (el.ValueKind != JsonValueKind.Object)
        {
            _errors.Add($"{path} must be an object.");
            return null;
        }
        int before = _errors.Count;
        string? id = Text(el, "id", path, required: true);
        if (el.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True)
            _errors.Add($"{path} is still marked draft: true; settle its todos, then remove the marker.");
        else if (draft.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.False))
            _errors.Add($"{path}.draft must be true or false.");
        CheckTodos(el, path);
        string? verdict = Text(el, "verdict", path, required: true);
        if (verdict is not (null or CorrelationEntry.Match or CorrelationEntry.Unmatched))
            _errors.Add($"{path}.verdict must be match or unmatched, got \"{verdict}\".");
        string? reason = Line(el, "reason", path);

        var entry = verdict == CorrelationEntry.Unmatched ? ReadUnmatched(el, path, id) : ReadMatch(el, path, id);
        if (entry?.Search is not null && reason is null)
            _errors.Add($"{path}.search needs the entry's reason, saying why the finding's search is set.");
        return _errors.Count > before || id is null || verdict is null ? null : entry! with { Reason = reason };
    }

    CorrelationEntry? ReadUnmatched(JsonElement el, string path, string? id)
    {
        foreach (var key in el.EnumerateObject().Select(p => p.Name).Where(k => !UnmatchedKeys.Contains(k)))
            _errors.Add($"{path}.{key}: an unmatched entry takes only {string.Join(", ", UnmatchedKeys)}; it drafts nothing.");
        return id is null ? null : new CorrelationEntry(id, CorrelationEntry.Unmatched);
    }

    CorrelationEntry? ReadMatch(JsonElement el, string path, string? id)
    {
        foreach (var key in el.EnumerateObject().Select(p => p.Name).Where(k => !MatchKeys.Contains(k)))
            _errors.Add($"{path}.{key} is not a recognized field; accepted fields: {string.Join(", ", MatchKeys)}.");

        JsonObject? argument = null;
        if (el.TryGetProperty("argument", out var given) && given.ValueKind != JsonValueKind.Null)
            argument = FindingArgumentReader.Read(given, $"{path}.argument", _errors);
        var argumentEdits = new ArgumentEditsReader(_errors).Read(el, path);
        if (argument is not null && argumentEdits is not null)
            _errors.Add($"{path}: give argument, which restates the whole argument, or argumentEdits, which changes parts of the one the finding holds, not both.");

        string? target = Text(el, "target", path);
        if (target is not null && (!IsXref(target) || Placeholder.IsPlaceholder(target)))
            _errors.Add($"{path}.target must be a tree person's xref, got \"{target}\".");

        return id is null ? null : new CorrelationEntry(id, CorrelationEntry.Match)
        {
            Argument = argument,
            ArgumentEdits = argumentEdits,
            Target = target,
            Source = ReadSourceEdit(el, path),
            Extract = Text(el, "extract", path),
            Search = ReadSearch(el, path),
            FactEdits = ReadFactEdits(el, path),
            Facts = ReadDraftItems(el, "facts", path, DraftFindingReader.ReadFacts),
            Relations = ReadDraftItems(el, "relations", path, DraftFindingReader.ReadRelations),
            Bind = ReadPairs(el, "bind", path, to => IsXref(to) && !Placeholder.IsPlaceholder(to), "a tree xref"),
            Rename = ReadRenames(el, path),
            Drop = ReadPlaceholders(el, path),
            People = ReadPeople(el, path),
            NotDuplicateOf = ReadNotDuplicates(el, path),
            SettleGaps = ReadTexts(el, "settleGaps", path),
            OpenGaps = ReadTexts(el, "openGaps", path),
        };
    }

    void CheckTodos(JsonElement el, string path)
    {
        if (!el.TryGetProperty("todos", out var todos)) return;
        if (todos.ValueKind != JsonValueKind.Array)
        {
            _errors.Add($"{path}.todos must be an array of {{code, message}}.");
            return;
        }
        int index = 0;
        foreach (var todo in todos.EnumerateArray())
        {
            string at = $"{path}.todos[{index++}]";
            if (todo.ValueKind != JsonValueKind.Object || !IsString(todo, "code") || !IsString(todo, "message")
                || todo.EnumerateObject().Any(p => p.Name is not ("code" or "message")))
                _errors.Add($"{at} must be {{code, message}}.");
        }
    }

    List<FactEdit> ReadFactEdits(JsonElement el, string path)
    {
        var edits = new List<FactEdit>();
        if (Map(el, "factEdits", path, "an index into draft.facts to its changes") is not { } map) return edits;
        foreach (var property in map.EnumerateObject())
        {
            string at = $"{path}.factEdits[\"{property.Name}\"]";
            if (!int.TryParse(property.Name, out int index) || index < 0 || index.ToString() != property.Name)
                _errors.Add($"{at}: the key must be an index into draft.facts.");
            if (property.Value.ValueKind != JsonValueKind.Object || !property.Value.EnumerateObject().Any())
            {
                _errors.Add($"{at} must be a non-empty object of {string.Join(", ", FactEditKeys)}.");
                continue;
            }
            CheckFactEdit(property.Value, at);
            edits.Add(new FactEdit(index, JsonNode.Parse(property.Value.GetRawText())!.AsObject()));
        }
        return edits;
    }

    void CheckFactEdit(JsonElement edit, string at)
    {
        foreach (var field in edit.EnumerateObject())
            if (EditFields.Fault(EditFields.Fact, field.Name, field.Value) is { } fault) _errors.Add($"{at}.{field.Name} {fault}.");
    }

    // The changes to draft.source, as given: each field checked, a null removing it.
    JsonObject? ReadSourceEdit(JsonElement el, string path)
    {
        if (!el.TryGetProperty("source", out var source) || source.ValueKind == JsonValueKind.Null) return null;
        string at = $"{path}.source";
        if (source.ValueKind != JsonValueKind.Object || !source.EnumerateObject().Any())
        {
            _errors.Add($"{at} must be a non-empty object of {string.Join(", ", SourceEditKeys)}.");
            return null;
        }
        foreach (var field in source.EnumerateObject())
            if (EditFields.Fault(EditFields.Source, field.Name, field.Value) is { } fault) _errors.Add($"{at}.{field.Name} {fault}.");
        return JsonNode.Parse(source.GetRawText())!.AsObject();
    }

    // The search that found the record, held to the finding's own rules for one.
    JsonObject? ReadSearch(JsonElement el, string path)
    {
        if (!el.TryGetProperty("search", out var search) || search.ValueKind == JsonValueKind.Null) return null;
        var (_, errors) = DraftFindingReader.ReadFoundSearch(search, $"{path}.search");
        _errors.AddRange(errors);
        return errors.Count > 0 ? null : JsonNode.Parse(search.GetRawText())!.AsObject();
    }

    List<JsonObject> ReadDraftItems<T>(
        JsonElement el, string name, string path, Func<JsonElement, string, (IReadOnlyList<T>, IReadOnlyList<string>)> read)
    {
        if (!el.TryGetProperty(name, out var list) || list.ValueKind == JsonValueKind.Null) return [];
        var (_, errors) = read(list, $"{path}.{name}");
        _errors.AddRange(errors);
        return errors.Count > 0 || list.ValueKind != JsonValueKind.Array
            ? []
            : [.. list.EnumerateArray().Select(item => JsonNode.Parse(item.GetRawText())!.AsObject())];
    }

    List<XrefPair> ReadPairs(JsonElement el, string name, string path, Func<string, bool> validTarget, string targetKind)
    {
        var pairs = new List<XrefPair>();
        if (Map(el, name, path, $"a placeholder to {targetKind}") is not { } map) return pairs;
        foreach (var property in map.EnumerateObject())
        {
            string at = $"{path}.{name}[\"{property.Name}\"]";
            string? to = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()!.Trim() : null;
            if (!Placeholder.IsPlaceholder(property.Name)) _errors.Add($"{at}: {property.Name} is not a @New...@ placeholder.");
            else if (to is null || !validTarget(to)) _errors.Add($"{at} must name {targetKind}, not {Describe(property.Value)}.");
            else pairs.Add(new XrefPair(property.Name, to));
        }
        return pairs;
    }

    List<XrefPair> ReadRenames(JsonElement el, string path)
    {
        var renames = ReadPairs(el, "rename", path, Placeholder.IsPlaceholder, "another @New...@ placeholder");
        foreach (var same in renames.Where(r => r.From == r.To))
            _errors.Add($"{path}.rename[\"{same.From}\"] must name a different placeholder.");
        return renames;
    }

    List<string> ReadPlaceholders(JsonElement el, string path)
    {
        var drop = ReadTexts(el, "drop", path);
        foreach (var (xref, index) in drop.Select((x, i) => (x, i)).Where(p => !Placeholder.IsPlaceholder(p.x)))
            _errors.Add($"{path}.drop[{index}] must be a @New...@ placeholder, got \"{xref}\".");
        return drop;
    }

    List<PersonPatch> ReadPeople(JsonElement el, string path)
    {
        var people = new List<PersonPatch>();
        if (Map(el, "people", path, "a placeholder to {name?, sex?}") is not { } map) return people;
        foreach (var property in map.EnumerateObject())
        {
            string at = $"{path}.people[\"{property.Name}\"]";
            int before = _errors.Count;
            if (!Placeholder.IsPlaceholder(property.Name)) _errors.Add($"{at}: {property.Name} is not a @New...@ placeholder.");
            var patch = property.Value;
            if (patch.ValueKind != JsonValueKind.Object || !patch.EnumerateObject().Any())
            {
                _errors.Add($"{at} must be a non-empty {{name?, sex?}}.");
                continue;
            }
            foreach (var key in patch.EnumerateObject().Select(p => p.Name).Where(k => k is not ("name" or "sex")))
                _errors.Add($"{at}.{key} is not a recognized field; accepted fields: name, sex.");
            string? name = Text(patch, "name", at);
            string? sex = Text(patch, "sex", at);
            if (name is not null && GedNamePayload.Split(name).Surname is null)
                _errors.Add($"{at}.name must be in GEDCOM form \"Given /Surname/\", got \"{name}\".");
            if (sex is not (null or "M" or "F")) _errors.Add($"{at}.sex must be M or F.");
            if (_errors.Count == before) people.Add(new PersonPatch(property.Name, name, sex));
        }
        return people;
    }

    List<NotDuplicate> ReadNotDuplicates(JsonElement el, string path)
    {
        var result = new List<NotDuplicate>();
        if (Map(el, "notDuplicateOf", path, "a placeholder to tree people") is not { } map) return result;
        foreach (var property in map.EnumerateObject())
        {
            string at = $"{path}.notDuplicateOf[\"{property.Name}\"]";
            var rivals = property.Value.ValueKind == JsonValueKind.Array
                ? property.Value.EnumerateArray().Select(r => r.ValueKind == JsonValueKind.String ? r.GetString()!.Trim() : "").ToList()
                : [];
            if (!Placeholder.IsPlaceholder(property.Name)) _errors.Add($"{at}: {property.Name} is not a @New...@ placeholder.");
            else if (rivals.Count == 0 || rivals.Any(r => !IsXref(r) || Placeholder.IsPlaceholder(r)))
                _errors.Add($"{at} must be a non-empty array of tree people's xrefs.");
            else result.Add(new NotDuplicate(property.Name, rivals));
        }
        return result;
    }

    List<string> ReadTexts(JsonElement el, string name, string path)
    {
        if (!el.TryGetProperty(name, out var list) || list.ValueKind == JsonValueKind.Null) return [];
        if (list.ValueKind != JsonValueKind.Array)
        {
            _errors.Add($"{path}.{name} must be an array of strings.");
            return [];
        }
        var texts = new List<string>();
        int index = 0;
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString())) texts.Add(item.GetString()!);
            else _errors.Add($"{path}.{name}[{index}] must be a non-blank string.");
            index++;
        }
        return texts;
    }

    JsonElement? Map(JsonElement el, string name, string path, string describes)
    {
        if (!el.TryGetProperty(name, out var map) || map.ValueKind == JsonValueKind.Null) return null;
        if (map.ValueKind == JsonValueKind.Object) return map;
        _errors.Add($"{path}.{name} must be an object mapping {describes}.");
        return null;
    }

    string? Text(JsonElement el, string name, string path, bool required = false)
    {
        if (!el.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            if (required) _errors.Add($"{path}.{name} is required.");
            return null;
        }
        if (value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())) return value.GetString()!.Trim();
        _errors.Add($"{path}.{name} must be a non-blank string.");
        return null;
    }

    // A one-line text such as a reason; absent is null.
    string? Line(JsonElement el, string name, string path)
    {
        if (!el.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return null;
        if (EditFields.IsLine(value)) return value.GetString()!.Trim();
        _errors.Add($"{path}.{name} must be one line of text, with no line break.");
        return null;
    }

    static bool IsString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String;

    static bool IsXref(string xref) => xref.Length > 2 && xref[0] == '@' && xref[^1] == '@' && !xref[1..^1].Contains('@');

    static string Describe(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? $"\"{value.GetString()}\"" : value.ValueKind.ToString().ToLowerInvariant();
}
