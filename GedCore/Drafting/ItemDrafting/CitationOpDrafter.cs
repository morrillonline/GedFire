using System.Text.Json.Nodes;
using static GedCore.Drafting.ItemDrafting.DraftOps;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>Drafts the citation ops that add evidence to facts and notes the record already holds.</summary>
internal sealed class CitationOpDrafter(CitationBuilder builder)
{
    // Citations added to facts the record already holds, one op per fact instance.
    public IEnumerable<JsonObject> FactCitationOps(List<Asserted> asserted, CitationSet citations)
    {
        foreach (var byFact in asserted.GroupBy(a => (a.Fact.Record, a.Fact.Tag, Date: a.Fact.Date?.ToUpperInvariant(), a.Fact.Place)))
        {
            var op = CitationOp(byFact.Key.Record, byFact.Key.Tag, byFact.Key.Date, byFact.Key.Place);
            AttachCitations(op, citations.ForFacts([.. byFact]));
            yield return Backed(op, byFact.Select(a => a.Finding.Id));
        }
    }

    // Comments citing no source, added to facts the record already holds, one op per fact instance.
    public static IEnumerable<JsonObject> CommentaryOps(IReadOnlyList<DraftFinding> group)
    {
        var comments = group.SelectMany(f => f.Facts.Where(x => x.CommentaryOnly).Select(x => (Finding: f, Fact: x)));
        foreach (var byFact in comments.GroupBy(c => (c.Fact.Record, c.Fact.Tag, Date: c.Fact.Date?.ToUpperInvariant(), c.Fact.Place)))
        {
            var op = CitationOp(byFact.Key.Record, byFact.Key.Tag, byFact.Key.Date, byFact.Key.Place);
            AttachCitations(op, [.. byFact.Select(c => c.Fact.Commentary!.Trim()).Distinct().Select(CommentaryCitation)]);
            yield return Backed(op, byFact.Select(c => c.Finding.Id));
        }
    }

    public JsonObject NoteOp(DraftNote note, DraftFinding owner, CitationSet citations)
    {
        var op = new JsonObject { ["op"] = "createOrUpdateNote", ["record"] = note.Record, ["text"] = note.Text };
        if (note.Match is not null) op["match"] = note.Match;
        if (note.Purpose is not null) op["purpose"] = note.Purpose;
        var cites = citations.WithCommentary(note.Cites.Select(c => (builder.NoteClaim(owner, c).Cite, c.Commentary)));
        AttachCitations(op, cites);
        return Backed(op, note.Cites.Select(c => c.Finding ?? owner.Id));
    }
}
