using GedCore.Apply;
using GedCore.Points;
using GedFire.Gen;

namespace GedFire.TargetSelection;

/// <summary>
/// The cards a run's writes on a person earn. Enrich person: each gap select_targets would list on the person before the
/// run (in xrefs mode, with belowQuay 3) that the run closes, by the rule the points preview pays a drawn card by; a
/// family's marriage gap is the husband's when he is in scope, else the wife's. Biography: a cited fact beyond identity,
/// birth, death and marriage that the person did not hold before, or a cited note whose text matches none of their notes
/// before once case, whitespace and punctuation are folded.
/// </summary>
internal static class RecordEarnings
{
    const int BelowQuay = EnrichRule.TopQuay;

    public static IEnumerable<Earning> Find(EarningTrees trees) =>
        trees.People.SelectMany(person => new[] { Enrich(trees, person), Biography(trees, person) }).OfType<Earning>();

    static Earning? Enrich(EarningTrees trees, GedIndividual now)
    {
        if (!trees.InScope(now, CardType.EnrichPerson)) return null;
        var honestRange = GapRules.Default.HonestRange;
        var was = trees.Was(now.Xref);
        var still = EnrichRule.Gaps(now, honestRange).ToHashSet();
        var marriages = now.FamSpouse.Where(f => MarriageHolder(trees, f) == now.Xref).Select(f => f.Xref).ToHashSet(StringComparer.Ordinal);
        var closed = EnrichRule.Gaps(was, honestRange).Where(gap => !still.Contains(gap))
            .Concat(EnrichRule.RaisedQuays(was, now))
            .Where(gap => gap.Record == now.Xref || marriages.Contains(gap.Record))
            .Distinct().ToList();
        if (closed.Count == 0) return null;

        var priced = trees.PricedAs(now.Xref);
        var listed = EnrichRule.ListedFacts(priced, honestRange, belowQuay: BelowQuay).Select(f => f.Entry);
        return new Earning(CardType.EnrichPerson, now.Xref, Describe(closed), CardPrices.EnrichPointsPerGap, CardPrices.Enrich(priced, listed), closed.Count);
    }

    static string? MarriageHolder(EarningTrees trees, GedFamily family) =>
        new[] { family.Husband, family.Wife }.OfType<GedIndividual>().FirstOrDefault(p => trees.InScope(p, CardType.EnrichPerson))?.Xref;

    static string Describe(IEnumerable<EnrichGap> gaps) =>
        string.Join("; ", gaps.GroupBy(g => (g.Tag, g.Record)).Select(fact => $"{fact.Key.Tag} {fact.Key.Record} ({string.Join(" and ", fact.Select(g => g.Part))})"));

    static Earning? Biography(EarningTrees trees, GedIndividual now)
    {
        if (!trees.InScope(now, CardType.Biography)) return null;
        var facts = trees.Changes.Biographies.FirstOrDefault(b => b.Record == now.Xref)?.Facts ?? [];
        bool note = AddsCitedNote(trees, now.Xref);
        if (facts.Count == 0 && !note) return null;

        var wrote = new[]
        {
            note ? $"cited note on {now.Xref} with text none of its notes held" : null,
            facts.Count > 0 ? $"cited {string.Join(", ", facts)}" : null,
        }.OfType<string>();
        return new Earning(CardType.Biography, now.Xref, string.Join("; ", wrote), CardPrices.BiographyPoints, CardPrices.Biography(trees.PricedAs(now.Xref)));
    }

    static bool AddsCitedNote(EarningTrees trees, string xref)
    {
        if (!trees.AfterDocument.ByXref.TryGetValue(xref, out var after)) return false;
        var held = trees.BeforeDocument.ByXref.TryGetValue(xref, out var before)
            ? before.ChildrenByTag("NOTE").Select(n => BiographyNotes.NormalizeText(n.FullValue())).ToHashSet(StringComparer.Ordinal)
            : [];
        return BiographyNotes.On(after).Any(n => !held.Contains(BiographyNotes.NormalizeText(n.FullValue())));
    }
}
