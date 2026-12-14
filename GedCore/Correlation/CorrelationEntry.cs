using System.Text.Json.Nodes;

namespace GedCore.Correlation;

/// <summary>
/// One entry of a correlation edit: what correlation decided for one finding, by its id. A match carries its argument and
/// the changes to the finding's draft; an unmatched entry carries nothing else.
/// </summary>
public sealed record CorrelationEntry(string Id, string Verdict)
{
    public const string Match = "match";
    public const string Unmatched = "unmatched";

    public bool IsMatch => Verdict == Match;

    public JsonObject? Argument { get; init; }

    /// <summary>The tree person draft.target is re-aimed at.</summary>
    public string? Target { get; init; }

    /// <summary>Changes to draft.facts by their index as read; a null value removes the field.</summary>
    public IReadOnlyList<FactEdit> FactEdits { get; init; } = [];

    public IReadOnlyList<JsonObject> Facts { get; init; } = [];
    public IReadOnlyList<JsonObject> Relations { get; init; } = [];

    /// <summary>Placeholder to tree xref.</summary>
    public IReadOnlyList<XrefPair> Bind { get; init; } = [];

    /// <summary>Placeholder to another placeholder.</summary>
    public IReadOnlyList<XrefPair> Rename { get; init; } = [];

    public IReadOnlyList<string> Drop { get; init; } = [];
    public IReadOnlyList<PersonPatch> People { get; init; } = [];

    /// <summary>Tree people excluded as a new person, set on the relation that creates them.</summary>
    public IReadOnlyList<NotDuplicate> NotDuplicateOf { get; init; } = [];

    public IReadOnlyList<string> SettleGaps { get; init; } = [];
    public IReadOnlyList<string> OpenGaps { get; init; } = [];

    /// <summary>Every commentary the entry writes, each with its path in the edit.</summary>
    public IEnumerable<(string Path, string Text)> Commentaries(string path)
    {
        foreach (var edit in FactEdits)
            if (edit.Changes["commentary"] is JsonValue value && value.TryGetValue(out string? text))
                yield return ($"{path}.factEdits[\"{edit.Index}\"].commentary", text);
        foreach (var found in ItemCommentaries(Facts, $"{path}.facts")) yield return found;
        foreach (var found in ItemCommentaries(Relations, $"{path}.relations")) yield return found;
    }

    static IEnumerable<(string, string)> ItemCommentaries(IReadOnlyList<JsonObject> items, string path)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (Text(items[i]["commentary"]) is { } own) yield return ($"{path}[{i}].commentary", own);
            if (items[i]["cites"] is not JsonArray cites) continue;
            for (int c = 0; c < cites.Count; c++)
                if (Text(cites[c]?["commentary"]) is { } cited) yield return ($"{path}[{i}].cites[{c}].commentary", cited);
        }
    }

    static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;
}

public sealed record FactEdit(int Index, JsonObject Changes);

public sealed record XrefPair(string From, string To);

public sealed record PersonPatch(string Xref, string? Name, string? Sex);

public sealed record NotDuplicate(string Xref, IReadOnlyList<string> Rivals);
