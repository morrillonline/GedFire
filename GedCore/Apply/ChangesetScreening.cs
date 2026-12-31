using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace GedCore.Apply;

/// <summary>
/// A changeset as screened: every handle and contract fault, and the ops that have none. With no fault,
/// <see cref="Changeset"/> is the whole changeset. With faults it holds only the sound ops, to be run for the further
/// faults they have and never written; it is null when no op is sound, or a fault lies outside any op.
/// </summary>
public sealed record ScreenedChangeset(string Json, Changeset? Changeset, IReadOnlyList<string> Errors);

public static partial class ChangesetScreening
{
    static readonly string[] Groups = ["newSources", "items"];

    [GeneratedRegex(@"^(newSources|items)\[\d+\]\.ops\[\d+\]")]
    private static partial Regex OpPath();

    /// <param name="tree">The tree the handles were read from; asked only when an op has one.</param>
    public static ScreenedChangeset Read(string text, Func<GedDocument> tree)
    {
        var handles = Handles.Expand(text, tree);
        var reading = Changeset.Read(handles.Json);
        // An op whose handle failed also lacks the fields the handle stood for, which is not a second fault.
        var errors = handles.Errors
            .Concat(reading.Errors.Where(e => !handles.Failed.Contains(OpPath().Match(e).Value)))
            .ToList();
        if (errors.Count == 0) return new(handles.Json, reading.Changeset, []);

        var faulty = handles.Failed
            .Concat(reading.Errors.Select(e => OpPath().Match(e).Value).Where(p => p.Length > 0))
            .ToHashSet(StringComparer.Ordinal);
        if (faulty.Count == 0 || Without(handles.Json, faulty) is not { } sound
            || Changeset.Read(sound).Changeset is not { } rest || rest.Items.Count + rest.NewSources.Count == 0)
            return new(handles.Json, null, errors);
        errors.Add($"not checked against the tree until fixed: {string.Join(", ", faulty.Order(StringComparer.Ordinal))}");
        return new(sound, rest, errors);
    }

    // The changeset without the named ops, the entries they emptied, and the people only they named.
    static string? Without(string json, IReadOnlySet<string> faulty)
    {
        if (JsonNode.Parse(json) is not JsonObject root) return null;
        foreach (string group in Groups)
        {
            if (root[group] is not JsonArray entries) continue;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                if (entries[i] is not JsonObject entry || entry["ops"] is not JsonArray ops) continue;
                for (int j = ops.Count - 1; j >= 0; j--)
                    if (faulty.Contains($"{group}[{i}].ops[{j}]")) ops.RemoveAt(j);
                if (ops.Count == 0) entries.RemoveAt(i);
                else DropUnnamedPeople(entry, ops);
            }
        }
        return root.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    static void DropUnnamedPeople(JsonObject entry, JsonArray ops)
    {
        if (entry["people"] is not JsonArray people) return;
        var named = ops.OfType<JsonObject>()
            .SelectMany(op => op.Select(field => field.Value))
            .OfType<JsonValue>()
            .Select(value => value.ToString())
            .ToHashSet(StringComparer.Ordinal);
        for (int i = people.Count - 1; i >= 0; i--)
            if (people[i]?["xref"]?.ToString() is { } xref && !named.Contains(xref)) people.RemoveAt(i);
    }
}
