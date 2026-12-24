using System.Text.Json.Nodes;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>
/// Gathers an item's claims into citations, one per source, page and grade. A citation says where the record is and
/// quotes none of it: the extract stays in the finding, as the reviewer's evidence.
/// </summary>
internal sealed class CitationBuilder(SourcePlan sources, CitableFindings citable)
{
    public static CitationSet Build(List<Claim> claims)
    {
        var result = new Dictionary<CiteKey, JsonObject>();
        foreach (var byKey in claims.GroupBy(c => c.Cite))
        {
            var citation = new JsonObject { ["source"] = byKey.Key.Source };
            if (byKey.Key.Locator is not null) citation["page"] = byKey.Key.Locator;
            if (byKey.Key.ReplacesPage is not null) citation["replacesPage"] = byKey.Key.ReplacesPage;
            citation["quay"] = byKey.Key.Quay;
            if (byKey.Select(c => c.Finding.Source).FirstOrDefault(s => s.ItemUrl is not null) is { } linked)
            {
                citation["url"] = linked.ItemUrl;
                if (linked.ItemTitle is not null) citation["urlTitle"] = linked.ItemTitle;
            }
            citation["findings"] = new JsonArray([.. byKey.Select(c => c.Finding.Id).Distinct().Select(id => (JsonNode)id)]);
            result[byKey.Key] = citation;
        }
        return new CitationSet(result);
    }

    /// <summary>The claim a note makes by citing a finding.</summary>
    public Claim NoteClaim(DraftCite cite)
    {
        var cited = citable.Find(cite.Finding!)!;
        return new Claim(cited, new CiteKey(sources.RefFor(cited), cited.Source.Locator, cite.Quay, cite.ReplacesPage));
    }
}
