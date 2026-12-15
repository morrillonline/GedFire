using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Drafting;

namespace GedCore.Correlation;

/// <summary>
/// Changes single parts of the identity argument a finding holds, so a correction need not restate the whole argument:
/// anchors and exclusions are replaced or removed by their index as read, then added, and the survey, cautions and
/// difficulty are rewritten. The result is held to every rule an argument meets on its own.
/// </summary>
public static class ArgumentEditor
{
    /// <returns>The edited argument, with every way the edit did not fit it; <paramref name="held"/> is left as it was.</returns>
    public static (JsonObject Argument, IReadOnlyList<string> Faults) Apply(JsonObject held, ArgumentEdits edits)
    {
        var argument = held.DeepClone().AsObject();
        var faults = new List<string>();
        EditList(argument, "anchors", edits.Anchors, edits.AddAnchors, faults);
        EditList(argument, "exclusions", edits.Exclusions, edits.AddExclusions, faults);
        foreach (var (name, value) in edits.Fields)
        {
            if (value is null) argument.Remove(name);
            else argument[name] = value.DeepClone();
        }
        if (argument["exclusions"] is JsonArray { Count: 0 }) argument.Remove("exclusions");

        using var edited = JsonDocument.Parse(argument.ToJsonString());
        FindingArgumentReader.Read(edited.RootElement, "argument", faults);
        return (argument, faults);
    }

    static void EditList(JsonObject argument, string name, IReadOnlyList<IndexedEdit> edits, IReadOnlyList<JsonNode> added, List<string> faults)
    {
        if (edits.Count == 0 && added.Count == 0) return;
        var list = argument[name] as JsonArray ?? [];
        foreach (var edit in edits.Where(e => e.Index >= list.Count))
            faults.Add($"argumentEdits.{name}[\"{edit.Index}\"]: argument.{name} has no entry {edit.Index}.");

        var inRange = edits.Where(e => e.Index < list.Count).ToList();
        foreach (var edit in inRange.Where(e => e.Value is not null)) list[edit.Index] = edit.Value!.DeepClone();
        // Removed from the end, so each index still names the entry it named as read.
        foreach (var edit in inRange.Where(e => e.Value is null).OrderByDescending(e => e.Index)) list.RemoveAt(edit.Index);
        foreach (var item in added.Where(item => !list.Any(heldItem => JsonNode.DeepEquals(heldItem, item)))) list.Add(item.DeepClone());
        argument[name] = list;
    }
}
