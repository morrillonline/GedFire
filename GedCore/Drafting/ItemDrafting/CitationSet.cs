using System.Text.Json.Nodes;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>The citations an item's claims merge into, one per source, page and grade.</summary>
internal sealed class CitationSet(Dictionary<CiteKey, JsonObject> citations)
{
    public List<JsonNode> ForFacts(List<Asserted> facts) =>
        WithCommentary(facts.Select(a => (a.Cite, a.Fact.Commentary)));

    /// <summary>
    /// One copy of each citation, carrying the commentary given to it; one source, page and grade is one
    /// citation, so commentaries several facts or cites give it are joined.
    /// </summary>
    public List<JsonNode> WithCommentary(IEnumerable<(CiteKey Cite, string? Commentary)> cites) =>
        [.. cites.GroupBy(c => c.Cite).Select(group =>
        {
            var citation = JsonNode.Parse(citations[group.Key].ToJsonString())!;
            var comments = group.Select(c => c.Commentary?.Trim()).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
            if (comments.Count > 0) citation["commentary"] = string.Join(" ", comments);
            return citation;
        })];
}
