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

    /// <summary>Why the edit is made, returned with the finding for the caller's log; never written to the finding.</summary>
    public string? Reason { get; init; }

    /// <summary>The whole argument, restated; null keeps the one the finding holds.</summary>
    public JsonObject? Argument { get; init; }

    /// <summary>Changes to single parts of the argument the finding holds; never given with <see cref="Argument"/>.</summary>
    public ArgumentEdits? ArgumentEdits { get; init; }

    /// <summary>The tree person draft.target is re-aimed at.</summary>
    public string? Target { get; init; }

    /// <summary>Changes to draft.source; a null value removes the field.</summary>
    public JsonObject? Source { get; init; }

    /// <summary>The extract with text added; it must keep every part of the one the finding holds.</summary>
    public string? Extract { get; init; }

    /// <summary>Misread spans of the extract replaced by the reading, in order, each before <see cref="Extract"/> is applied.</summary>
    public IReadOnlyList<ExtractEdit> ExtractEdits { get; init; } = [];

    /// <summary>The search that found the finding's record, set in place of any the finding holds.</summary>
    public JsonObject? Search { get; init; }

    /// <summary>Changes to draft.facts by their index as read; a null value removes the field, and a null edit the fact.</summary>
    public IReadOnlyList<FactEdit> FactEdits { get; init; } = [];

    /// <summary>Changes to draft.relations by their index as read.</summary>
    public IReadOnlyList<RelationEdit> RelationEdits { get; init; } = [];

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
            foreach (var found in EditCommentaries(edit.Changes, edit.Cites, $"{path}.factEdits[\"{edit.Index}\"]")) yield return found;
        foreach (var edit in RelationEdits)
            foreach (var found in EditCommentaries(edit.Changes, edit.Cites, $"{path}.relationEdits[\"{edit.Index}\"]")) yield return found;
        foreach (var found in ItemCommentaries(Facts, $"{path}.facts")) yield return found;
        foreach (var found in ItemCommentaries(Relations, $"{path}.relations")) yield return found;
    }

    static IEnumerable<(string, string)> EditCommentaries(JsonObject? changes, IReadOnlyList<CiteEdit> cites, string path)
    {
        if (Text(changes?["commentary"]) is { } own) yield return ($"{path}.commentary", own);
        foreach (var cite in cites)
            if (Text(cite.Changes["commentary"]) is { } cited) yield return ($"{path}.cites[\"{cite.Index}\"].commentary", cited);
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

/// <summary>Changes to one draft fact by its index as read; null <see cref="Changes"/> removes the fact.</summary>
public sealed record FactEdit(int Index, JsonObject? Changes)
{
    /// <summary>Changes to the fact's cites by their index as read.</summary>
    public IReadOnlyList<CiteEdit> Cites { get; init; } = [];

    public bool RemovesFact => Changes is null;
}

/// <summary>Changes to one draft relation by its index as read: its commentary, and its cites'.</summary>
public sealed record RelationEdit(int Index, JsonObject? Changes)
{
    public bool RemovesRelation => Changes is null;

    public IReadOnlyList<CiteEdit> Cites { get; init; } = [];
}

/// <summary>Changes to one cite of a fact or relation by its index as read.</summary>
public sealed record CiteEdit(int Index, JsonObject Changes);

/// <summary>A misread span of the extract, which occurs in it exactly once, and the reading that replaces it.</summary>
public sealed record ExtractEdit(string Replace, string With);

/// <summary>One element of a list, named by its index as read: replaced by <see cref="Value"/>, or removed when it is null.</summary>
public sealed record IndexedEdit(int Index, JsonNode? Value);

/// <summary>
/// Changes to the argument a finding holds, part by part: anchors and exclusions replaced or removed by index and added,
/// and the survey, cautions and difficulty rewritten. A null field value removes the field.
/// </summary>
public sealed record ArgumentEdits
{
    public IReadOnlyList<IndexedEdit> Anchors { get; init; } = [];
    public IReadOnlyList<JsonNode> AddAnchors { get; init; } = [];
    public IReadOnlyList<IndexedEdit> Exclusions { get; init; } = [];
    public IReadOnlyList<JsonNode> AddExclusions { get; init; } = [];

    /// <summary>identity, cautions and difficulty, as given.</summary>
    public JsonObject Fields { get; init; } = [];
}

public sealed record XrefPair(string From, string To);

public sealed record PersonPatch(string Xref, string? Name, string? Sex);

public sealed record NotDuplicate(string Xref, IReadOnlyList<string> Rivals);
