using GedCore.Apply;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>
/// Expands a finding's facts and links into the assertions made on its behalf: one from the finding itself,
/// at its grade, and one for each finding it cites, as that finding's own record.
/// </summary>
internal sealed class AssertionExpander(SourcePlan sources, IRecordHistory history, CitableFindings citable)
{
    public IEnumerable<Asserted> Assert(DraftFinding finding, DraftFact fact)
    {
        yield return new Asserted(finding, fact, new CiteKey(sources.RefFor(finding), finding.Source.Locator, fact.Quay, fact.ReplacesPage));
        foreach (var cite in fact.Cites)
        {
            var cited = citable.Find(cite.Finding!)!;
            var claim = fact with { Quay = cite.Quay, Excerpt = cite.Excerpt, Class = null, Information = null, Cites = [], Commentary = cite.Commentary, ReplacesPage = null };
            yield return new Asserted(cited, claim, new CiteKey(sources.RefFor(cited), cited.Source.Locator, cite.Quay));
        }
    }

    public IEnumerable<AssertedRelation> AssertRelation(DraftFinding finding, DraftRelation relation)
    {
        yield return new AssertedRelation(finding, relation, new CiteKey(sources.RefFor(finding), finding.Source.Locator, relation.Quay, relation.ReplacesPage));
        foreach (var cite in relation.Cites)
        {
            var cited = citable.Find(cite.Finding!)!;
            var claim = relation with { Quay = cite.Quay, Excerpt = cite.Excerpt, Cites = [], Commentary = cite.Commentary, ReplacesPage = null };
            yield return new AssertedRelation(cited, claim, new CiteKey(sources.RefFor(cited), cited.Source.Locator, cite.Quay));
        }
    }

    // A citation without a page only adds to a held citation of its source that has none: stated without a page,
    // it would otherwise take over a held citation of that source on another page.
    public IEnumerable<string> PagelessCitationErrors(List<Asserted> asserted)
    {
        foreach (var a in asserted.Where(a => a.Cite.Locator is null).DistinctBy(a => (a.Finding.Id, a.Fact.Record, a.Fact.Tag, a.Fact.Date, a.Fact.Place)))
        {
            var held = history.FactsOn(a.Fact.Record, a.Fact.Tag).Where(f => Selects(a.Fact, f));
            if (!held.Any(f => f.Citations.Any(c => c.Source == a.Cite.Source && c.Page is null)))
                yield return $"finding \"{a.Finding.Id}\" has no locator, but the {a.Fact.Tag} on {a.Fact.Record} it cites holds no citation of {a.Cite.Source} without a page; a citation without a page only adds to such a citation, so give source.locator.";
        }
    }

    // The held instances a citeOnly fact's date and place select, as the citation op's match will.
    static bool Selects(DraftFact fact, ExistingFact held) =>
        (fact.Date is null || held.Date is not null && NodeBuilder.PadDay(held.Date.ToUpperInvariant()) == NodeBuilder.PadDay(fact.Date.ToUpperInvariant()))
        && (fact.Place is null || held.Place == fact.Place);
}
