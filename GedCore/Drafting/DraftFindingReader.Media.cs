using System.Text.Json;
using GedCore.Apply;

namespace GedCore.Drafting;

public sealed partial class DraftFindingReader
{
    /// <summary>Reads draft_changeset's media entries, each at <c>media[i]</c>; an absent list is none.</summary>
    public static (IReadOnlyList<DraftMedia> Media, IReadOnlyList<string> Errors) ReadMedia(JsonElement media)
    {
        var reader = new DraftFindingReader();
        var result = new List<DraftMedia>();
        if (media.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return (result, []);
        if (media.ValueKind != JsonValueKind.Array)
            return (result, ["media must be an array of media entries."]);

        int index = 0;
        foreach (var element in media.EnumerateArray())
            if (reader.ReadMediaEntry(element, $"media[{index++}]") is { } entry) result.Add(entry);
        return (result, reader._errors);
    }

    DraftMedia? ReadMediaEntry(JsonElement el, string path)
    {
        if (!IsObject(el, path, "xref", "title", "files", "attachTo", "portrait")) return null;
        int before = _errors.Count;
        string? xref = Text(el, "xref", path);
        if (xref is not null && !IsXref(xref)) _errors.Add($"{path}.xref must be an xref such as \"@M1@\", got \"{xref}\".");
        string? title = Text(el, "title", path);
        var files = el.TryGetProperty("files", out var given) && given.ValueKind != JsonValueKind.Null
            ? ReadList(el, "files", path, ReadMediaFile)
            : null;
        if (files is { Count: 0 } && _errors.Count == before) _errors.Add($"{path}.files must hold at least one file.");
        var attachTo = ReadList(el, "attachTo", path, ReadMediaLink);
        bool? portrait = el.TryGetProperty("portrait", out var flag) && flag.ValueKind != JsonValueKind.Null ? ReadFlag(el, "portrait", path) : null;

        if (files is null && (xref is null || Placeholder.IsPlaceholder(xref)))
            _errors.Add($"{path}.files is required for a new media object; only an existing object, named by xref, keeps its held files.");
        else if (files is null && title is null && attachTo.Count == 0 && portrait is null && _errors.Count == before)
            _errors.Add($"{path} changes nothing: give files, title, attachTo or portrait.");
        if (_errors.Count > before) return null;
        return new DraftMedia(xref, title, files, attachTo) { Portrait = portrait };
    }

    DraftMediaFile? ReadMediaFile(JsonElement el, string path)
    {
        if (!IsObject(el, path, "path", "mediaType", "medium", "title")) return null;
        string? file = Text(el, "path", path, required: true);
        string? mediaType = Text(el, "mediaType", path, required: true);
        if (file is null || mediaType is null) return null;
        return new DraftMediaFile(file, mediaType, Text(el, "medium", path), Text(el, "title", path));
    }

    DraftMediaLink? ReadMediaLink(JsonElement el, string path)
    {
        if (!IsObject(el, path, "person", "family", "title")) return null;
        string? person = Text(el, "person", path);
        string? family = Text(el, "family", path);
        if (person is null == (family is null))
        {
            _errors.Add($"{path} links exactly one of person and family.");
            return null;
        }
        string xref = person ?? family!;
        if (!IsXref(xref))
        {
            _errors.Add($"{path}.{(person is null ? "family" : "person")} must be an xref such as \"@I1@\", got \"{xref}\".");
            return null;
        }
        return new DraftMediaLink(person, family, Text(el, "title", path));
    }
}
