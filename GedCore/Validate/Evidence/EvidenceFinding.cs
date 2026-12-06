using System.Text.Json;

namespace GedCore.Validate.Evidence;

/// <summary>A finding as the evidence checks read it: its id, its verbatim extract, and the record it was read from.</summary>
public sealed record EvidenceFinding(string Id, string Extract, FindingRecord? Record);

/// <summary>One person a record names. <see cref="Xref"/> is the tree person the record person is bound to.</summary>
public sealed record RecordPerson(string Name, string? Xref, bool HasAge, bool HasBirthYear, string? MaidenName);

/// <summary>A relationship a record states, by index into its persons: child-of, parent-of, spouse-of or sibling-of.</summary>
public sealed record RecordRelationship(string Type, int From, int To);

/// <summary>The record a finding was read from (record schema 1.2): its persons, the relationships it states, and its own event date.</summary>
public sealed record FindingRecord(IReadOnlyList<RecordPerson> Persons, IReadOnlyList<RecordRelationship> Relationships, string? EventDate)
{
    /// <summary>Reads a record object already checked against the record schema; fields it lacks are left empty.</summary>
    public static FindingRecord Read(JsonElement record) => new(
        [.. Array(record, "persons").Select(p => new RecordPerson(
            Text(p, "name") ?? "", Text(p, "xref"), p.TryGetProperty("age", out _), p.TryGetProperty("birthYear", out _), Text(p, "maidenName")))],
        [.. Array(record, "relationships").Select(r => new RecordRelationship(
            Text(r, "type") ?? "", r.TryGetProperty("from", out var from) ? from.GetInt32() : -1, r.TryGetProperty("to", out var to) ? to.GetInt32() : -1))],
        record.TryGetProperty("event", out var recordEvent) ? Text(recordEvent, "date") : null);

    static IEnumerable<JsonElement> Array(JsonElement node, string name) =>
        node.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array ? array.EnumerateArray() : [];

    static string? Text(JsonElement node, string name) =>
        node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
