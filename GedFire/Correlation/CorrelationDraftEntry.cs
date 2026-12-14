using System.Text.Json.Nodes;
using GedCore.Correlation;

namespace GedFire.Correlation;

/// <summary>The entry draft_correlation proposes for one finding, marked draft until the agent finishes it.</summary>
public sealed class CorrelationDraftEntry(string id)
{
    public string Id { get; } = id;
    public List<CorrelationTodo> Todos { get; } = [];
    public string? Verdict { get; set; }
    public JsonObject? Argument { get; set; }
    public int Exclusions { get; set; }
    public List<XrefPair> Bind { get; } = [];
    public List<string> Drop { get; } = [];
    public List<XrefPair> Rename { get; } = [];
    public List<PersonPatch> People { get; } = [];

    public void Todo(string code, string message) => Todos.Add(new CorrelationTodo(code, message));

    /// <summary>The entry in the correlation schema, each optional key only when it holds something.</summary>
    public JsonObject ToJson()
    {
        var entry = new JsonObject
        {
            ["id"] = Id,
            ["draft"] = true,
            ["todos"] = new JsonArray([.. Todos.Select(t => (JsonNode)new JsonObject { ["code"] = t.Code, ["message"] = t.Message })]),
        };
        if (Verdict is not null) entry["verdict"] = Verdict;
        if (Argument is not null) entry["argument"] = Argument.DeepClone();
        if (Bind.Count > 0) entry["bind"] = Map(Bind);
        if (Rename.Count > 0) entry["rename"] = Map(Rename);
        if (Drop.Count > 0) entry["drop"] = new JsonArray([.. Drop.Select(x => JsonValue.Create(x))]);
        if (People.Count > 0)
            entry["people"] = new JsonObject(People.Select(p => KeyValuePair.Create(p.Xref, (JsonNode?)new JsonObject { ["name"] = p.Name })));
        return entry;
    }

    static JsonObject Map(IEnumerable<XrefPair> pairs) =>
        new(pairs.Select(p => KeyValuePair.Create(p.From, (JsonNode?)JsonValue.Create(p.To))));
}
