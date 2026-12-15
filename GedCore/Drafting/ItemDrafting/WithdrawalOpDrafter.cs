using System.Text.Json.Nodes;
using GedCore.Apply;
using static GedCore.Drafting.ItemDrafting.DraftOps;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>Drafts the deletion of withdrawn facts. Like a removal, a withdrawal's evidence belongs in a cited note.</summary>
internal sealed class WithdrawalOpDrafter(IRecordHistory history)
{
    // A withdrawn fact is deleted with its citations kept in a note.
    public IEnumerable<JsonObject> FactWithdrawals(
        List<(DraftFinding Finding, DraftFact Fact)> withdrawals, List<DraftDecision> decisions)
    {
        foreach (var byFact in withdrawals.GroupBy(w => (w.Fact.Record, w.Fact.Tag, Date: w.Fact.Date?.ToUpperInvariant(), w.Fact.Place, Value: w.Fact.Value?.Trim())))
        {
            var (record, tag, date, place, value) = byFact.Key;
            List<string> findingIds = [.. byFact.Select(w => w.Finding.Id).Distinct()];
            string selector = date is null && place is null && value is null ? "" : $" ({Describe(date, place, value)})";
            var held = history.FactsOn(record, tag)
                .Where(e => (date is null || e.Date is not null && Specificity.SameDate(e.Date, date))
                         && (place is null || e.Place is not null && Specificity.SamePlace(e.Place, place))
                         && (value is null || string.Equals(e.Value?.Trim(), value, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (held.Count != 1)
            {
                decisions.Add(new DraftDecision(DraftDecisionKinds.Open, held.Count == 0
                    ? $"{record} holds no {tag}{selector} to withdraw; nothing was drafted for it"
                    : $"{held.Count} {tag} facts on {record} match{selector}; give the date, place or value of the one to withdraw", findingIds));
                continue;
            }

            var op = new JsonObject { ["op"] = "deleteVital", ["record"] = record, ["fact"] = tag };
            if (Selector(held[0], value is not null) is { } match) op["match"] = match;

            string reasons = string.Join("; ", byFact.Select(w => w.Fact.Withdraw).Distinct());
            decisions.Add(new DraftDecision(DraftDecisionKinds.Resolved,
                $"withdrawn: {tag} on {record} ({Describe(held[0].Date, held[0].Place, value is null ? null : held[0].Value)}), {reasons}", findingIds));
            yield return Backed(op, findingIds);
        }
    }

    // The held instance's own date and place, and its value when the finding named it by value.
    static JsonObject? Selector(ExistingFact held, bool byValue)
    {
        var match = new JsonObject();
        if (byValue && held.Value is not null) match["value"] = held.Value;
        if (held.Date is not null) match["date"] = held.Date;
        if (held.Place is not null) match["place"] = held.Place;
        return match.Count == 0 ? null : match;
    }
}
