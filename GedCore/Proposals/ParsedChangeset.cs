using System.Text.Json;
using GedCore.Drafting;

namespace GedCore.Proposals;

/// <summary>
/// A finished changeset read once for the proposal: its claims, its findings table, the new people and sources it
/// declares, and the names it can give the records it writes on.
/// </summary>
internal sealed class ParsedChangeset
{
    public required string Name { get; init; }
    public required string Sha256 { get; init; }
    public required int ItemCount { get; init; }
    public required IReadOnlyList<PrintedBlock>? Printed { get; init; }
    public required IReadOnlyList<ProposalClaim> Claims { get; init; }

    /// <summary>The findings table's rows by id, the first of each.</summary>
    public required IReadOnlyDictionary<string, JsonElement> Findings { get; init; }

    /// <summary>The rows of the findings the changeset drafts (those with an item), in table order.</summary>
    public required IReadOnlyList<JsonElement> Drafted { get; init; }

    /// <summary>Each new person the changeset declares, by placeholder, with their name as prose writes it.</summary>
    public required IReadOnlyDictionary<string, string> People { get; init; }

    /// <summary>Every item's people declarations as one array, as an op's summary names a new person.</summary>
    public required JsonElement Declarations { get; init; }

    /// <summary>The title of each source the changeset creates, by placeholder.</summary>
    public required IReadOnlyDictionary<string, string> NewSources { get; init; }

    /// <summary>Each family a link names, with the couple the changeset places in it.</summary>
    public required IReadOnlyDictionary<string, (string? Husband, string? Wife)> Families { get; init; }

    /// <summary>The changeset, or null with each reason it cannot be presented added to <paramref name="errors"/>.</summary>
    public static ParsedChangeset? Read(ProposalChangeset changeset, List<string> errors)
    {
        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(changeset.Json);
            root = document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            errors.Add($"{changeset.Name} is not valid JSON: {ex.Message}");
            return null;
        }
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{changeset.Name} has no items to present.");
            return null;
        }
        if (!root.TryGetProperty("findings", out var table) || table.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{changeset.Name} carries no findings; only a changeset drafted by draft_changeset can be presented.");
            return null;
        }

        var rows = table.EnumerateArray().Where(f => Json.Text(f, "id") is not null).ToList();
        var findings = rows.GroupBy(f => Json.Text(f, "id")!).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var claims = ProposalClaim.Of(root);
        int before = errors.Count;
        foreach (var claim in claims)
            foreach (string id in claim.FindingIds.Where(id => !findings.ContainsKey(id)))
                errors.Add($"{changeset.Name}: operation {claim.Number} cites finding {id}, which the changeset does not carry.");
        if (errors.Count > before) return null;

        return new ParsedChangeset
        {
            Name = changeset.Name,
            Sha256 = changeset.Sha256,
            ItemCount = items.GetArrayLength(),
            Printed = changeset.Printed,
            Claims = claims,
            Findings = findings,
            Drafted = [.. rows.Where(f => Json.Number(f, "item") is not null).DistinctBy(f => Json.Text(f, "id"))],
            People = Json.Array(root, "items").SelectMany(i => Json.Array(i, "people"))
                .Where(p => Json.Text(p, "xref") is not null && Json.Text(p, "name") is not null)
                .GroupBy(p => Json.Text(p, "xref")!).ToDictionary(g => g.Key, g => GedNamePayload.Plain(Json.Text(g.First(), "name")), StringComparer.Ordinal),
            NewSources = Json.Array(root, "newSources")
                .Select(s => (Xref: Json.Text(s, "xref"), Title: Json.Array(s, "ops").Select(o => Json.Text(o, "title")).FirstOrDefault(t => t is not null)))
                .Where(s => s.Xref is not null && s.Title is not null).GroupBy(s => s.Xref!).ToDictionary(g => g.Key, g => g.First().Title!, StringComparer.Ordinal),
            Families = Couples(claims),
            Declarations = JsonSerializer.SerializeToElement(Json.Array(root, "items").SelectMany(i => Json.Array(i, "people")).ToList()),
        };
    }

    static Dictionary<string, (string?, string?)> Couples(IReadOnlyList<ProposalClaim> claims)
    {
        var families = new Dictionary<string, (string?, string?)>(StringComparer.Ordinal);
        foreach (var claim in claims)
        {
            string? family = Json.Text(claim.Op, "family");
            if (family is null) continue;
            var couple = claim.Kind switch
            {
                "createOrUpdateSpouse" => (Json.Text(claim.Op, "person"), Json.Text(claim.Op, "spouse")),
                "createOrUpdateChild" => (Json.Text(claim.Op, "husb"), Json.Text(claim.Op, "wife")),
                _ => (null, null),
            };
            if (!families.TryGetValue(family, out var held) || held is (null, null)) families[family] = couple;
        }
        return families;
    }

    /// <summary>The ids of the findings behind one citation: those it names, else the op's findings whose locator is its page.</summary>
    public IReadOnlyList<string> FindingsOf(ProposalClaim claim, ClaimCitation citation)
    {
        var named = Json.Strings(citation.Citation, "findings");
        if (named.Count > 0) return named;
        return [.. claim.FindingIds.Where(id => Findings.TryGetValue(id, out var row) && Json.Object(row, "source") is { } source
            && Json.Text(source, "locator") == citation.Page && (Json.Text(source, "ref") is not { } sourceRef || sourceRef == citation.Source))];
    }
}
