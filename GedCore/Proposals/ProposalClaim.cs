using System.Text.Json;
using System.Text.Json.Nodes;

namespace GedCore.Proposals;

/// <summary>One citation a claim carries, with what it is on: the fact, the family a link is cited on, or a marriage.</summary>
internal sealed record ClaimCitation(string On, JsonElement Citation)
{
    public string? Source => Json.Text(Citation, "source");
    public string? Page => Json.Filled(Citation, "page");
    public int? Quay => Json.Number(Citation, "quay");
    public string? Commentary => Json.Filled(Citation, "commentary");
    public bool IsVoid => Source == GedRecord.VoidPointer;
}

/// <summary>
/// One op of a changeset as the proposal presents it: a fact, link, note, citation or removal the reviewer rules on.
/// <see cref="Key"/> says what the claim is about, so a fix pass can pair it with the same claim in the denied changeset, and
/// <see cref="Fingerprint"/> says whether it changed.
/// </summary>
internal sealed record ProposalClaim(int Number, JsonElement Op, string Key, string Fingerprint)
{
    public string Kind => Json.Text(Op, "op") ?? "";
    public string? Record => Json.Text(Op, "record");
    public string? Tag => Json.Text(Op, "fact")?.ToUpperInvariant();
    public IReadOnlyList<string> FindingIds => Json.Strings(Op, "findings");

    /// <summary>Every citation the op carries, the op's own first.</summary>
    public IEnumerable<ClaimCitation> Citations
    {
        get
        {
            string on = Tag is { } tag ? $"{tag} of {Record}" : Record ?? "";
            foreach (var c in Json.Array(Op, "citations")) yield return new ClaimCitation(on, c);
            foreach (var c in Json.Array(Op, "familyCitations")) yield return new ClaimCitation($"family {Json.Text(Op, "family")}", c);
            if (Json.Object(Op, "marriage") is { } marriage)
                foreach (var c in Json.Array(marriage, "citations")) yield return new ClaimCitation($"MARR of {Json.Text(Op, "family")}", c);
        }
    }

    /// <summary>The op's claims, numbered C1, C2 … in op order across the changeset's items.</summary>
    public static IReadOnlyList<ProposalClaim> Of(JsonElement root)
    {
        var claims = new List<ProposalClaim>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var notes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var op in Json.Array(root, "items").SelectMany(item => Json.Array(item, "ops")))
        {
            string key = KeyOf(op, notes);
            int n = seen[key] = seen.GetValueOrDefault(key) + 1;
            claims.Add(new ProposalClaim(claims.Count + 1, op, n > 1 ? $"{key}#{n}" : key, FingerprintOf(op)));
        }
        return claims;
    }

    static string KeyOf(JsonElement op, Dictionary<string, int> notes)
    {
        string? record = Json.Text(op, "record");
        string? tag = Json.Text(op, "fact")?.ToUpperInvariant();
        return Json.Text(op, "op") switch
        {
            "createOrUpdateVital" => $"fact|{record}|{tag}|{(EntryText.IsSingleValued(tag) ? "" : Json.Object(op, "match") is { } match ? Json.Canonical(match) : Payload(op))}",
            "createOrUpdateCitation" => $"citation|{record}|{tag ?? (Json.Has(op, "recordLevel") ? "family" : "note")}|{Json.Canonical(Json.Object(op, "match"))}|{Json.Text(op, "note")}",
            "createOrUpdateNote" => $"note|{record}|{Json.Text(op, "note") ?? (notes[record ?? ""] = notes.GetValueOrDefault(record ?? "") + 1).ToString()}",
            "createOrUpdateSpouse" => $"spouse|{Json.Text(op, "person")}|{Json.Text(op, "spouse")}",
            "createOrUpdateChild" => $"child|{Json.Text(op, "family")}|{Json.Text(op, "child")}",
            "createOrUpdateParent" => $"parent|{Json.Text(op, "person")}|{Json.Text(op, "role")}|{Json.Text(op, "parent")}",
            "createOrUpdatePerson" => $"person|{Json.Text(op, "person")}",
            _ => $"{Json.Text(op, "op")}|{FingerprintOf(op)}",
        };
    }

    static string Payload(JsonElement op) => $"{Json.Text(op, "date")}|{Json.Text(op, "value")}|{Json.Text(op, "place")}";

    // The op with the finding ids it names left out: a fix pass that only renumbers its findings changes no claim.
    static string FingerprintOf(JsonElement op)
    {
        var node = JsonNode.Parse(op.GetRawText())!;
        Strip(node);
        using var stripped = JsonDocument.Parse(node.ToJsonString());
        return Json.Canonical(stripped.RootElement);
    }

    static void Strip(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            obj.Remove("findings");
            foreach (var (_, child) in obj.ToList()) if (child is not null) Strip(child);
        }
        else if (node is JsonArray array)
            foreach (var child in array) if (child is not null) Strip(child);
    }
}
