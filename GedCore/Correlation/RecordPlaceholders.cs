using System.Text.Json.Nodes;

namespace GedCore.Correlation;

/// <summary>
/// Keeps each record person's <c>placeholder</c>, the draft's new person who stands for them, in step with the draft: a
/// bound placeholder becomes the record person's xref, a renamed one follows, and a dropped one is removed.
/// </summary>
public static class RecordPlaceholders
{
    public static void Bind(JsonObject file, string placeholder, string xref)
    {
        foreach (var person in Linked(file, placeholder))
        {
            person.Remove("placeholder");
            person["xref"] = xref;
        }
    }

    public static void Rename(JsonObject file, string from, string to)
    {
        foreach (var person in Linked(file, from)) person["placeholder"] = to;
    }

    public static void Remove(JsonObject file, string placeholder)
    {
        foreach (var person in Linked(file, placeholder)) person.Remove("placeholder");
    }

    static List<JsonObject> Linked(JsonObject file, string placeholder) =>
        file["record"]?["persons"] is JsonArray persons
            ? [.. persons.OfType<JsonObject>().Where(p => DraftXrefs.Text(p["placeholder"]) == placeholder)]
            : [];
}
