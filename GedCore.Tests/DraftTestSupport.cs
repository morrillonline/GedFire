using System.Text;
using System.Text.Json;
using GedCore.Apply;
using GedCore.Drafting;

namespace GedCore.Tests;

/// <summary>Builders, a lookup and readers of the drafted changeset, shared by the tests that drive ChangesetDrafter.</summary>
internal static class DraftTestSupport
{
    public const string LonePerson = "0 HEAD\n1 GEDC\n2 VERS 7.0\n0 @I1@ INDI\n1 NAME Hiram /Test/\n1 SEX M\n0 TRLR\n";

    public sealed class FakeLookup(
        Dictionary<string, string>? sources = null, Dictionary<string, string>? names = null,
        Dictionary<string, ExistingFact[]>? facts = null, Dictionary<string, string[]>? notes = null,
        Dictionary<string, string[]>? couples = null) : IDraftLookup
    {
        public IReadOnlyList<ExistingFact> FactsOn(string record, string tag) =>
            facts?.GetValueOrDefault($"{record}|{tag}") ?? [];
        public IReadOnlyList<string> NotesOn(string record) => notes?.GetValueOrDefault(record) ?? [];
        public string? FindSource(string title, string? author) => sources?.GetValueOrDefault(title);
        public string? PersonName(string xref) => names?.GetValueOrDefault(xref);
        public IReadOnlyList<string> FamiliesOfCouple(string partner, string otherPartner) =>
            couples?.GetValueOrDefault($"{partner}+{otherPartner}") ?? couples?.GetValueOrDefault($"{otherPartner}+{partner}") ?? [];
    }

    public static DraftSource Memorial(string locator = "Memorial #1", string? url = null, string cls = "derivative", string info = "primary") =>
        new("Find a Grave", null, url, locator, null, cls, info);

    public static DraftFact Fact(string tag, string? date, string? place, int quay = 2, string record = "@I1@", string? excerpt = null) =>
        new(record, tag, date, place, quay, null, null, excerpt);

    public static DraftFact Text(string tag, string value, int quay, string record = "@I1@") =>
        new(record, tag, null, null, quay, null, null, null, value);

    public static DraftFinding Finding(
        string id, DraftSource source, string extract, IReadOnlyList<DraftFact> facts,
        string xref = "@I1@", string? card = "enrich-death", string? name = null, IReadOnlyList<DraftNote>? notes = null) =>
        new(id, source, extract, new DraftTarget(xref, card, name), facts, notes ?? []);

    public static ExistingFact Held(string? date, string? place = null) => new(date, place, []);

    public static JsonElement ChangesetOf(DraftResult result) => JsonDocument.Parse(result.Changeset!.ToJsonString()).RootElement;

    public static JsonElement[] Ops(DraftResult result) =>
        [.. ChangesetOf(result).GetProperty("items").EnumerateArray().SelectMany(i => i.GetProperty("ops").EnumerateArray())];

    public static JsonElement[] OpsOf(DraftResult result, string kind) =>
        [.. Ops(result).Where(o => o.GetProperty("op").GetString() == kind)];

    public static string Verb(JsonElement op) => op.GetProperty("op").GetString()!;

    /// <summary>Validates the changeset against <see cref="LonePerson"/> without writing.</summary>
    public static ApplyResult DryRun(DraftResult result) =>
        ChangesetApplier.Run(Encoding.UTF8.GetBytes(LonePerson), Changeset.Parse(result.Changeset!.ToJsonString()), [1], dryRun: true);
}
