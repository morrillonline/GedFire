using System.Text.Json.Nodes;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>Merges an item's claims into citations: every extract of one source, page and grade becomes one dataText.</summary>
internal sealed class CitationBuilder(SourcePlan sources, CitableFindings citable)
{
    public CitationSet Build(List<Claim> claims, List<DraftDecision> decisions, List<string> errors)
    {
        var result = new Dictionary<CiteKey, JsonObject>();
        foreach (var byKey in claims.GroupBy(c => c.Cite))
        {
            var extracts = byKey.Select(c => c.Extract).Distinct().ToList();
            if (extracts.Count > 1)
                decisions.Add(new DraftDecision(DraftDecisionKinds.MergedCitation,
                    $"{extracts.Count} extracts merged into one dataText for {byKey.Key.Source}, {PageOf(byKey.Key)}",
                    [.. byKey.Select(c => c.Finding.Id).Distinct()]));

            var citation = new JsonObject { ["source"] = byKey.Key.Source };
            if (byKey.Key.Locator is not null) citation["page"] = byKey.Key.Locator;
            if (byKey.Key.ReplacesPage is not null) citation["replacesPage"] = byKey.Key.ReplacesPage;
            citation["dataText"] = string.Join(" … ", extracts);
            citation["quay"] = byKey.Key.Quay;
            citation["findings"] = new JsonArray([.. byKey.Select(c => c.Finding.Id).Distinct().Select(id => (JsonNode)id)]);
            result[byKey.Key] = citation;
        }

        foreach (var clash in result.GroupBy(c => (c.Key.Source, c.Key.Locator, Text: (string)c.Value["dataText"]!)).Where(g => g.Count() > 1))
            errors.Add($"the citations of {clash.Key.Source} on {PageOf(clash.First().Key)} carry the same extract at different grades; give each differently graded fact its own excerpt or locator.");
        return new CitationSet(result);
    }

    /// <summary>The claim a note makes by citing another finding.</summary>
    public Claim NoteClaim(DraftFinding owner, DraftCite cite)
    {
        var cited = citable.Cited(owner, cite)!;
        return new Claim(cited, new CiteKey(sources.RefFor(cited), cited.Source.Locator, cite.Quay), cite.Excerpt ?? cited.Extract);
    }

    static string PageOf(CiteKey cite) => cite.Locator is null ? "no page" : $"page \"{cite.Locator}\"";
}
