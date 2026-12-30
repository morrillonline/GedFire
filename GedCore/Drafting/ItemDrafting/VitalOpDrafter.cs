using System.Text.Json.Nodes;
using GedCore.Contract;
using static GedCore.Drafting.ItemDrafting.DraftOps;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>
/// Drafts the createOrUpdateVital ops: one op per distinct value of a repeatable fact, and one reconciled op for
/// a single-valued fact, placed among the instances the record already holds.
/// </summary>
internal sealed class VitalOpDrafter(IRecordHistory history)
{
    // The findings' claims on one single-valued fact once they agree, with the instance the record holds.
    sealed record ReconciledFact(
        string Record, string Tag, List<Asserted> Facts, FactKey Key, List<FactClaim> Claims, FactResolution Resolution, ExistingFact? Held);

    const string ContestAdvice = "Write a note on the conflict, or give the fact replaceHeld with the reason";

    public IEnumerable<JsonObject> VitalOps(List<Asserted> asserted, CitationSet citations, List<DraftDecision> decisions)
    {
        foreach (var byTag in asserted.GroupBy(a => (a.Fact.Record, a.Fact.Tag)))
        {
            var existing = history.FactsOn(byTag.Key.Record, byTag.Key.Tag);
            if (RepeatableFacts.IsRepeatable(byTag.Key.Tag))
            {
                foreach (var op in RepeatableOps([.. byTag], existing, citations, decisions)) yield return op;
            }
            else
            {
                foreach (var op in AlternateNameOps([.. byTag.Where(a => a.Fact.IsAlternateName)], citations, decisions)) yield return op;
                List<Asserted> primary = [.. byTag.Where(a => !a.Fact.IsAlternateName)];
                if (primary.Count > 0 && SingleValuedOp(byTag.Key.Record, byTag.Key.Tag, primary, existing, citations, decisions) is { } single)
                    yield return SelectPrimaryName(single, byTag.Key.Record, byTag.Key.Tag);
            }
        }
    }

    // Beside an alternate name, an op on the primary one has to say which name it means: the first.
    JsonObject SelectPrimaryName(JsonObject op, string record, string tag)
    {
        if (tag == "NAME" && history.PrimaryNameAmongSeveral(record) is { } primary && !op.ContainsKey("match"))
            op["match"] = new JsonObject { ["value"] = primary };
        return op;
    }

    IEnumerable<JsonObject> AlternateNameOps(List<Asserted> facts, CitationSet citations, List<DraftDecision> decisions) =>
        facts.GroupBy(a => FactKeyOf(a.Fact)).Select(name =>
            VitalOp(name.Key with { ReplacedCitations = null }, [.. name], new Placement(null, true, null), citations, decisions));

    // One op per distinct value, each placed by its date among the instances the record holds.
    IEnumerable<JsonObject> RepeatableOps(
        List<Asserted> facts, IReadOnlyList<ExistingFact> existing, CitationSet citations, List<DraftDecision> decisions)
    {
        if (facts.Any(a => a.Fact.ReplaceHeld is not null))
            decisions.Add(new DraftDecision(DraftDecisionKinds.Open,
                $"replaceHeld applies to single-valued facts; {facts[0].Fact.Tag} on {facts[0].Fact.Record} may occur more than once, so it was ignored",
                [.. facts.Select(a => a.Finding.Id).Distinct()]));
        foreach (var value in facts.GroupBy(a => FactKeyOf(a.Fact)))
        {
            var (key, placement) = Place(value.Key, existing);
            yield return VitalOp(key, [.. value], placement, citations, decisions);
        }
    }

    // An instance on the fact's date is updated by its date, and an undated one with the fact's value is dated by that value;
    // otherwise the fact is added.
    static (FactKey Key, Placement Placement) Place(FactKey key, IReadOnlyList<ExistingFact> existing)
    {
        if (RepeatableFacts.InstanceOnDate(existing, key.Date, key.Value, key.Substructures.Length > 0) is { Date: { } heldDate } onDate)
            // A year that names a fuller held date leaves that date as it is.
            return (Specificity.SameDate(heldDate, key.Date!) ? key : key with { Date = heldDate },
                new Placement(new JsonObject { ["date"] = heldDate }, false, onDate));
        if (RepeatableFacts.UndatedInstanceWithValue(existing, key) is { } undated)
            // A held place that says as much as the fact's is kept.
            return (undated.Place is { } heldPlace && key.Place is not null && Specificity.PlaceSupersedes(heldPlace, key.Place) ? key with { Place = null } : key,
                new Placement(new JsonObject { ["value"] = undated.Value }, false, undated));
        return (key, new Placement(null, true, null));
    }

    // A single-valued fact is written once. Findings that differ only in how much they say are reconciled (see
    // SingleValuedFactResolver); values that disagree, or text facts such as a NAME, are left open for the author.
    JsonObject? SingleValuedOp(
        string record, string tag, List<Asserted> facts, IReadOnlyList<ExistingFact> existing,
        CitationSet citations, List<DraftDecision> decisions)
    {
        var findingIds = facts.Select(a => a.Finding.Id).Distinct().ToList();
        var keys = facts.Select(a => FactKeyOf(a.Fact) with { Value = Stated(a.Fact) }).Distinct().ToList();
        bool reconcilable = (facts.All(a => Stated(a.Fact) is null) || facts.All(a => Stated(a.Fact) is not null))
            && keys.Select(k => (k.Substructures, k.ReplacedCitations)).Distinct().Count() == 1;
        if (!reconcilable)
        {
            if (keys.Count > 1)
            {
                decisions.Add(new DraftDecision(DraftDecisionKinds.Open,
                    $"{tag} on {record} is given {keys.Count} different values; choose one, nothing was drafted for it", findingIds));
                return null;
            }
            return VitalOp(keys[0], facts, new Placement(null, false, existing.FirstOrDefault()), citations, decisions);
        }

        var claims = facts.Select(a => new FactClaim(
            a.Finding.Id, a.Fact.Date, a.Fact.Place, a.Fact.Quay,
            DraftChecks.Ceiling(a.Fact.Class ?? a.Finding.Source.Class, a.Fact.Information ?? a.Finding.Source.Information), Stated(a.Fact))).ToList();
        var resolution = SingleValuedFactResolver.Resolve(claims);
        if (resolution.Conflict)
        {
            decisions.Add(new DraftDecision(DraftDecisionKinds.Open, ConflictDetail(record, tag, claims, resolution.Recommended), findingIds));
            return null;
        }

        return WriteReconciled(new ReconciledFact(record, tag, facts, keys[0], claims, resolution, existing.FirstOrDefault()), citations, decisions);
    }

    JsonObject? WriteReconciled(ReconciledFact fact, CitationSet citations, List<DraftDecision> decisions)
    {
        var (record, tag, facts, firstKey, claims, resolution, held) = fact;
        string? date = resolution.CombinedDate ?? (resolution.DateFrom is { } d ? claims[d].Date : null);
        string? place = resolution.PlaceFrom is { } p ? claims[p].Place : null;
        string? name = resolution.ValueFrom is { } v ? claims[v].Value : null;
        var attached = facts.Where((_, i) => !resolution.Excluded.Contains(i)).ToList();
        string? replaceReason = attached.Select(a => a.Fact.ReplaceHeld).FirstOrDefault(r => r is not null);

        var attachedIds = attached.Select(a => a.Finding.Id).Distinct().ToList();
        var judged = date is null ? null
            : HeldDateJudge.Judge(new HeldDateClaim($"{tag} on {record}", held, date, attached.Max(a => a.Fact.Quay), replaceReason, attachedIds));
        bool contested = judged?.Outcome == HeldOutcome.Contested;
        // A contested date is kept; a place that says more than the record's is still added beside it.
        bool addsPlaceBesideContest = contested && place is not null && RefinesPlace(held?.Place, place);
        if (judged?.Decision is { } judgement)
            decisions.Add(WithJudgementDetail(judgement, contested, addsPlaceBesideContest, place, attachedIds));
        if (judged?.Outcome == HeldOutcome.Skip || contested && !addsPlaceBesideContest) return null;

        bool writesPlace = place is not null
            && (replaceReason is not null || !HeldIsMoreSpecific(held?.Place, place, Specificity.PlaceSupersedes));
        // The date the record already holds is not rewritten just to accompany a place the record keeps.
        bool writesDate = judged?.Outcome == HeldOutcome.Write
            && !(place is not null && !writesPlace && held?.Date is { } heldDate && date is not null && Specificity.SameDate(heldDate, date));
        date = judged?.Date ?? date;
        bool replacesHeld = judged?.Replaces == true;

        foreach (int i in resolution.Excluded)
            decisions.Add(new DraftDecision(DraftDecisionKinds.Open,
                $"{claims[i].FindingId}'s {claims[i].Date} for {tag} on {record} does not fit the chosen date {date}, so its citation was not attached; check it",
                [claims[i].FindingId]));

        if (!contested && (claims.Select(c => (c.Date, c.Place, c.Value)).Distinct().Count() > 1 || !writesDate && date is not null || !writesPlace && place is not null))
            decisions.Add(new DraftDecision(DraftDecisionKinds.Resolved,
                ResolvedDetail(record, tag, claims, resolution, date, place, name, writesDate, writesPlace, attached), attachedIds));

        if (!writesDate && !writesPlace && name is null)
            return date is null && place is null && held is not ({ Date: not null } or { Place: not null })
                ? VitalOp(firstKey with { Value = FactPayloads.Occurred }, attached, new Placement(null, false, held), citations, decisions)
                : CitationOnlyOp(record, tag, held, attached, citations, decisions);

        var key = firstKey with
        {
            Date = writesDate ? date!.ToUpperInvariant() : null, Place = writesPlace ? place : null, Value = name,
            ReplacedCitations = firstKey.ReplacedCitations ?? (replacesHeld ? "drop" : null),
        };
        // The citations of a contradicted value are not restated onto the value that replaces it.
        return VitalOp(key, attached, new Placement(null, false, replacesHeld ? null : held), citations, decisions);
    }

    static DraftDecision WithJudgementDetail(
        DraftDecision judgement, bool contested, bool addsPlaceBesideContest, string? place, List<string> attachedIds) =>
        judgement with
        {
            Detail = judgement.Detail + (!contested ? "" : addsPlaceBesideContest
                ? $"; the finding's more detailed place {place} was added, and its citation sits beside the record's date. "
                : "; nothing was drafted for it. ") + (contested ? ContestAdvice : ""),
            Findings = attachedIds,
        };

    // A place that says more than the record's and agrees with it, or a place where the record has none.
    static bool RefinesPlace(string? held, string given) =>
        held is null || Specificity.PlaceSupersedes(given, held) && !Specificity.PlaceSupersedes(held, given);

    // The record's own value is kept when it says as much as the finding, even spelled differently; only an identical value is rewritten as is.
    static bool HeldIsMoreSpecific(string? held, string given, Func<string, string, bool> supersedes) =>
        held is not null && supersedes(held, given) && held != given;

    JsonObject CitationOnlyOp(
        string record, string tag, ExistingFact? held, List<Asserted> attached, CitationSet citations, List<DraftDecision> decisions)
    {
        var op = CitationOp(record, tag, held?.Date, held?.Place);

        var cites = citations.ForFacts(attached);
        if (held is not null && !Drops(attached))
            cites.AddRange(RestatedCitations(
                new FactKey(record, tag, null, null, null, "", null), held, cites, [.. attached.Select(a => a.Finding.Id).Distinct()], decisions));
        AttachCitations(op, cites);
        return Backed(op, attached.Select(a => a.Finding.Id));
    }

    static string ConflictDetail(string record, string tag, List<FactClaim> claims, int recommended)
    {
        var values = claims.GroupBy(c => (c.Date, c.Place, c.Value)).Select(g => $"{Describe(g.Key.Date, g.Key.Place, g.Key.Value)} ({string.Join(", ", g.Select(c => c.FindingId))}; QUAY {g.Max(c => c.Quay)})");
        var best = claims[recommended];
        return $"{tag} on {record} is given {claims.Select(c => (c.Date, c.Place, c.Value)).Distinct().Count()} different values: {string.Join("; ", values)}; " +
               $"recommended {best.FindingId} ({Describe(best.Date, best.Place, best.Value)}, QUAY {best.Quay}); nothing was drafted for it, choose one";
    }

    static string ResolvedDetail(
        string record, string tag, List<FactClaim> claims, FactResolution resolution, string? date, string? place, string? name,
        bool writesDate, bool writesPlace, List<Asserted> attached)
    {
        string kept = string.Join(", ", new[]
        {
            Source("date", resolution.DateFrom, claims), Source("place", resolution.PlaceFrom, claims), Source("name", resolution.ValueFrom, claims),
            resolution.CombinedDate is null ? null : "the findings' bounds combined for the date",
        }.OfType<string>());
        string cited = string.Join(", ", attached.Select(a => a.Finding.Id).Distinct());
        string improvement = !writesDate && !writesPlace && name is null
            ? "; no improvement, the record already holds as much, so only the citations are added"
            : date is not null && !writesDate || place is not null && !writesPlace
                ? "; the record already holds a more specific " + (date is not null && !writesDate ? "date" : "place") + ", which is kept"
                : "";
        return $"resolved: {tag} on {record}, kept {kept} ({Describe(date, place, name)}), cited {cited}{improvement}";
    }

    static string? Source(string what, int? index, List<FactClaim> claims) =>
        index is { } i ? $"{claims[i].FindingId} for the {what} (QUAY {claims[i].Quay})" : null;

    // An event's Y says only that it happened, which any date or place the findings give says too.
    static string? Stated(DraftFact fact) => FactPayloads.IsOccurrence(fact.Tag, fact.Value) ? null : fact.Value;

    static FactKey FactKeyOf(DraftFact fact) =>
        new(fact.Record, fact.Tag, fact.Date?.ToUpperInvariant(), fact.Place, fact.Value,
            string.Join('|', fact.Substructures.Select(s => $"{s.Tag}={s.Value}")),
            fact.Tag == "NAME" ? fact.ReplacedCitations ?? "drop" : fact.ReplacedCitations);

    JsonObject VitalOp(FactKey key, List<Asserted> facts, Placement placement, CitationSet citations, List<DraftDecision> decisions)
    {
        var cites = citations.ForFacts(facts);
        if (placement.Instance is { } instance && !Drops(facts))
            cites.AddRange(RestatedCitations(key, instance, cites, [.. facts.Select(a => a.Finding.Id).Distinct()], decisions));

        var op = new JsonObject { ["op"] = "createOrUpdateVital", ["record"] = key.Record, ["fact"] = key.Tag };
        AddPayload(op, key);
        if (placement.Match is not null) op["match"] = placement.Match;
        if (placement.Add) op["mode"] = "add";
        if (facts[0].Fact.Substructures.Count > 0)
            op["substructures"] = new JsonArray([.. facts[0].Fact.Substructures.Select(s => (JsonNode)new JsonObject { ["tag"] = s.Tag, ["value"] = s.Value })]);
        if (key.ReplacedCitations is { } disposition and not "keep") op["replacedCitations"] = disposition;
        AttachCitations(op, cites);
        return Backed(op, facts.Select(a => a.Finding.Id));
    }

    // A citation the finding drops is not stated again by the op that drops it.
    static bool Drops(List<Asserted> facts) => facts.Any(a => a.Fact.ReplacedCitations == "drop");

    static void AddPayload(JsonObject op, FactKey key)
    {
        if (key.Value is not null) op["value"] = key.Value;
        if (key.Date is not null) op["date"] = key.Date;
        if (key.Place is not null) op["place"] = key.Place;
    }

    // A page stated for a source the fact already cites replaces the old page unless the old citation is stated again.
    static IEnumerable<JsonNode> RestatedCitations(FactKey fact, ExistingFact instance, List<JsonNode> drafted, List<string> findings, List<DraftDecision> decisions)
    {
        foreach (var existing in instance.Citations)
        {
            bool sameSource = drafted.Any(d => (string?)d["source"] == existing.Source);
            bool pageStated = drafted.Any(d => (string?)d["source"] == existing.Source && (string?)d["page"] == existing.Page);
            if (!sameSource || pageStated) continue;

            decisions.Add(new DraftDecision(DraftDecisionKinds.KeptCitation,
                $"{fact.Tag} on {fact.Record} already cites {existing.Source} at \"{existing.Page}\"; stated again so the new page does not replace it", findings));
            var restated = new JsonObject { ["source"] = existing.Source };
            if (existing.Page is not null) restated["page"] = existing.Page;
            if (existing.Quay is { } quay) restated["quay"] = quay;
            yield return restated;
        }
    }
}
