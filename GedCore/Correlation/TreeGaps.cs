using System.Text.Json.Nodes;
using GedCore.Apply;
using GedCore.Drafting;

namespace GedCore.Correlation;

/// <summary>
/// The gaps a matched finding owes to what the tree holds, recomputed on every correlation. A citation cannot create or
/// change a fact, so a citeOnly fact the tree does not hold at its date and place is a gap; and a lead (a fact graded
/// QUAY 0) never creates or changes a fact, so one that states more than the tree holds is a gap.
/// </summary>
public sealed class TreeGaps(IRecordHistory tree)
{
    public const string CiteOnlyPrefix = "citeOnly: ";
    public const string LeadPrefix = "lead: ";

    /// <summary>Whether the gap is one this class recomputes, so a stale one can be cleared before the fresh ones are added.</summary>
    public static bool IsRecomputed(string gap) =>
        gap.StartsWith(CiteOnlyPrefix, StringComparison.Ordinal) || gap.StartsWith(LeadPrefix, StringComparison.Ordinal);

    public IReadOnlyList<string> For(JsonObject draft) =>
        [.. DraftXrefs.Objects(draft, "facts").Select(Fact.Read).OfType<Fact>()
            .Select(fact => fact.CiteOnly ? CiteOnlyGap(fact) : fact.IsLead ? LeadGap(fact) : null)
            .OfType<string>()];

    string? CiteOnlyGap(Fact fact)
    {
        if (Placeholder.IsPlaceholder(fact.Record))
            return $"{CiteOnlyPrefix}{fact.Tag} on {fact.Record} is a new record the tree does not hold, so there is no fact to cite: drop citeOnly so the finding writes it.";
        var held = tree.FactsOn(fact.Record, fact.Tag);
        if (held.Any(e => (fact.Date is null || FindingDates.Same(e.Date, fact.Date)) && (fact.Place is null || FindingDates.Same(e.Place, fact.Place))))
            return null;
        if (held.FirstOrDefault(e => FindingDates.MoreSpecific(e.Date, fact.Date) && (fact.Place is null || FindingDates.Same(e.Place, fact.Place))) is { } finer)
            return $"{CiteOnlyPrefix}the tree holds {Describe(finer)} for {fact.Tag} on {fact.Record}, more specific than this finding's {fact.Says}: " +
                   "drop citeOnly; the draft then keeps the tree's date and adds this finding's citation.";
        return $"{CiteOnlyPrefix}the tree holds {Held(held)} for {fact.Tag} on {fact.Record}, but this finding states {fact.Says}; " +
               "a citation cannot create or change a fact: drop citeOnly so the finding writes it, or correct the finding's value.";
    }

    string? LeadGap(Fact fact)
    {
        const string Rule = "a lead never creates or changes a fact: capture the record it copies and correlate that, or trim the fact to what the tree holds.";
        if (Placeholder.IsPlaceholder(fact.Record))
            return $"{LeadPrefix}{fact.Tag} on {fact.Record} is graded QUAY 0 and states {fact.Says} for a record the tree does not hold; {Rule}";
        var held = tree.FactsOn(fact.Record, fact.Tag);
        bool covered = (fact.Date is not null || fact.Place is not null)
            && held.Any(e => (fact.Date is null || FindingDates.Covers(e.Date, fact.Date)) && (fact.Place is null || FindingPlaces.Covers(e.Place, fact.Place)));
        return covered ? null : $"{LeadPrefix}{fact.Tag} on {fact.Record} is graded QUAY 0 and states {fact.Says}, where the tree holds {Held(held)}; {Rule}";
    }

    static string Held(IReadOnlyList<ExistingFact> held) => held.Count == 0 ? "none" : string.Join("; ", held.Select(Describe));

    static string Describe(ExistingFact fact) =>
        string.Join(", ", new[] { fact.Date, fact.Place }.Where(p => !string.IsNullOrEmpty(p))) is { Length: > 0 } text ? text : "no date or place";

    sealed record Fact(string Record, string Tag, string? Date, string? Place, string? Value, bool CiteOnly, bool IsLead)
    {
        public string Says => string.Join(", ", new[] { Date, Place, Value }.OfType<string>()) is { Length: > 0 } text ? text : "no date or place";

        public static Fact? Read(JsonObject fact)
        {
            if (DraftXrefs.Text(fact["record"]) is not { } record || DraftXrefs.Text(fact["fact"]) is not { } tag) return null;
            bool citeOnly = Flag(fact, "citeOnly");
            bool lead = !citeOnly && fact["withdraw"] is null && !Flag(fact, "commentaryOnly")
                        && fact["quay"] is JsonValue quay && quay.TryGetValue(out int grade) && grade == 0;
            return new Fact(record, tag.ToUpperInvariant(), DraftXrefs.Text(fact["date"]), DraftXrefs.Text(fact["place"]),
                DraftXrefs.Text(fact["value"]), citeOnly, lead);
        }

        static bool Flag(JsonObject fact, string name) => fact[name] is JsonValue flag && flag.TryGetValue(out bool on) && on;
    }
}
