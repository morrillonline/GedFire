using System.Text.Json.Nodes;
using GedCore.Apply;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>A drafted media op and the label of the item it stands in.</summary>
internal sealed record MediaOp(string Label, JsonObject Op);

/// <summary>
/// Drafts each media entry as one createOrUpdateMedia op. An existing object named without files has its held files
/// restated, so its title, links or portrait mark change and nothing else; a portrait mark is the medium of its images.
/// </summary>
internal sealed class MediaOpDrafter(IDraftLookup lookup)
{
    public IReadOnlyList<MediaOp> Draft(IReadOnlyList<DraftMedia> media, List<DraftDecision> decisions, List<string> errors)
    {
        var ops = new List<MediaOp>();
        for (int m = 0; m < media.Count; m++)
            if (Op(media[m], $"media[{m}]", decisions, errors) is { } op) ops.Add(op);
        return ops;
    }

    MediaOp? Op(DraftMedia entry, string path, List<DraftDecision> decisions, List<string> errors)
    {
        int before = errors.Count;
        var files = FilesOf(entry, path, errors);
        if (files is not null && entry.Portrait is { } portrait) files = Marked(files, portrait, path, errors);
        foreach (var (link, l) in entry.AttachTo.Select((link, l) => (link, l)))
            if (!Placeholder.IsPlaceholder(link.Person ?? link.Family!) && lookup.HasRecord(link.Person ?? link.Family!) == false)
                errors.Add($"{path}.attachTo[{l}] names {link.Person ?? link.Family}, which is not a record in the document.");
        if (files is null || errors.Count > before) return null;

        string label = entry.Xref ?? files[0].Path;
        if (entry.Portrait is { } marked)
            decisions.Add(new DraftDecision(DraftDecisionKinds.Resolved,
                marked ? $"media {label}: marked as a portrait" : $"media {label}: no longer marked as a portrait", []));
        return new MediaOp(Label(label, entry.Title), Build(entry, files));
    }

    List<DraftMediaFile>? FilesOf(DraftMedia entry, string path, List<string> errors)
    {
        if (entry.Files is not null) return [.. entry.Files];
        if (lookup.MediaRecord(entry.Xref!) is not { } held)
        {
            errors.Add($"{path}.xref {entry.Xref} is not a media object in the document; give files to create one with a @New<token>@ xref.");
            return null;
        }
        // The op prefixes media/ to a relative path that lacks it, so such a path cannot be written back unchanged.
        if (held.Files.FirstOrDefault(f => !MediaPaths.IsAbsoluteUrl(f.Path) && !f.Path.StartsWith("media/", StringComparison.Ordinal)) is { } outside)
        {
            errors.Add($"{path}: {entry.Xref}'s file \"{outside.Path}\" is outside media/, so it cannot be restated unchanged; give its files in full.");
            return null;
        }
        return [.. held.Files];
    }

    static List<DraftMediaFile>? Marked(List<DraftMediaFile> files, bool portrait, string path, List<string> errors)
    {
        if (!files.Any(IsImage))
        {
            errors.Add($"{path}.portrait: the object has no image file to {(portrait ? "mark" : "unmark")} as a portrait.");
            return null;
        }
        return [.. files.Select(f => !IsImage(f) ? f
            : portrait ? f with { Medium = MediaMedium.Portrait }
            : IsPortraitMedium(f.Medium) ? f with { Medium = null }
            : f)];
    }

    static bool IsImage(DraftMediaFile file) => file.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);

    static bool IsPortraitMedium(string? medium) => string.Equals(medium, MediaMedium.Portrait, StringComparison.OrdinalIgnoreCase);

    static JsonObject Build(DraftMedia entry, List<DraftMediaFile> files)
    {
        var op = new JsonObject { ["op"] = "createOrUpdateMedia" };
        if (entry.Xref is not null) op["xref"] = entry.Xref;
        if (entry.Title is not null) op["title"] = entry.Title;
        op["files"] = new JsonArray([.. files.Select(f => (JsonNode)File(f))]);
        if (entry.AttachTo.Count > 0) op["attachTo"] = new JsonArray([.. entry.AttachTo.Select(l => (JsonNode)Link(l))]);
        return op;
    }

    static JsonObject File(DraftMediaFile file)
    {
        var node = new JsonObject { ["path"] = file.Path, ["mediaType"] = file.MediaType };
        if (file.Medium is not null) node["medium"] = file.Medium;
        if (file.Title is not null) node["title"] = file.Title;
        return node;
    }

    static JsonObject Link(DraftMediaLink link)
    {
        var node = new JsonObject();
        if (link.Person is not null) node["person"] = link.Person;
        if (link.Family is not null) node["family"] = link.Family;
        if (link.Title is not null) node["title"] = link.Title;
        return node;
    }

    // The changeset refuses a garbled string anywhere in an item, so a garbled title is left out of the label.
    static string Label(string label, string? title) =>
        title is not null && GarbledText.Find(title) is null ? $"{label} media: {title}" : $"{label} media";
}
