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
        foreach (var byFact in withdrawals.GroupBy(w => (w.Fact.Record, w.Fact.Tag, Date: w.Fact.Date?.ToUpperInvariant(), w.Fact.Place)))
        {
            var (record, tag, date, place) = byFact.Key;
            List<string> findingIds = [.. byFact.Select(w => w.Finding.Id).Distinct()];
            string selector = date is null && place is null ? "" : $" ({Describe(date, place, null)})";
            var held = history.FactsOn(record, tag)
                .Where(e => (date is null || e.Date is not null && Specificity.SameDate(e.Date, date))
                         && (place is null || e.Place is not null && Specificity.SamePlace(e.Place, place)))
                .ToList();
            if (held.Count != 1)
            {
                decisions.Add(new DraftDecision(DraftDecisionKinds.Open, held.Count == 0
                    ? $"{record} holds no {tag}{selector} to withdraw; nothing was drafted for it"
                    : $"{held.Count} {tag} facts on {record} match{selector}; give the date or place of the one to withdraw", findingIds));
                continue;
            }

            var op = new JsonObject { ["op"] = "deleteVital", ["record"] = record, ["fact"] = tag };
            if (held[0].Date is not null || held[0].Place is not null)
            {
                var match = new JsonObject();
                if (held[0].Date is not null) match["date"] = held[0].Date;
                if (held[0].Place is not null) match["place"] = held[0].Place;
                op["match"] = match;
            }

            string reasons = string.Join("; ", byFact.Select(w => w.Fact.Withdraw).Distinct());
            decisions.Add(new DraftDecision(DraftDecisionKinds.Resolved,
                $"withdrawn: {tag} on {record} ({Describe(held[0].Date, held[0].Place, null)}), {reasons}", findingIds));
            yield return Backed(op, findingIds);
        }
    }
}
