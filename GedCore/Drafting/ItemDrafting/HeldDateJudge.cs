namespace GedCore.Drafting.ItemDrafting;

/// <summary>Contested: the record's date stands against a contradicting finding and is kept for the author to settle.</summary>
internal enum HeldOutcome { Write, Keep, Skip, Contested }

/// <summary>Date is what to write when it differs from the finding's (a combined bound); Replaces marks a contradicted value being replaced.</summary>
internal sealed record HeldDate(HeldOutcome Outcome, string? Date = null, bool Replaces = false, DraftDecision? Decision = null);

/// <summary>The findings' date for one fact, set against the fact the record holds.</summary>
internal sealed record HeldDateClaim(
    string Fact, ExistingFact? Held, string Date, int Quay, string? ReplaceReason, IReadOnlyList<string> Findings);

/// <summary>
/// Decides whether a finding's date is written over the date the record holds. Precision decides only between
/// dates that can both be true; a contradiction is settled by the evidence (an uncited or lower-graded value
/// gives way) or left open.
/// </summary>
internal static class HeldDateJudge
{
    public static HeldDate Judge(HeldDateClaim claim)
    {
        var (fact, heldFact, date, _, replaceReason, _) = claim;
        string? held = heldFact?.Date;
        if (held is null || Specificity.SameDate(held, date)) return new HeldDate(HeldOutcome.Write);

        if (replaceReason is not null)
            return new HeldDate(HeldOutcome.Write, Replaces: !Specificity.Consistent(held, date),
                Decision: Resolved($"{fact}: the record's {held} replaced with {date} as the author directs, {replaceReason}"));

        if (Specificity.IsBound(held) && Specificity.IsBound(date))
            return JudgeBounds(claim, held, date);

        if (Specificity.DateSupersedes(held, date))
            return JudgeAgainstMoreSpecificHeld(claim, held, date);

        if (!Specificity.IsApproximate(date) && !Specificity.Fits(held, date))
            return JudgeAgainstLessSpecificHeld(claim, held, date);

        return new HeldDate(HeldOutcome.Write);
    }

    static HeldDate JudgeBounds(HeldDateClaim claim, string held, string date)
    {
        string fact = claim.Fact;
        return Specificity.CombineBounds(held, date, out var combined) switch
        {
            Specificity.BoundOverlap.Combined when Specificity.SameDate(combined!, held) => new HeldDate(HeldOutcome.Keep),
            Specificity.BoundOverlap.Combined => new HeldDate(HeldOutcome.Write, combined,
                Decision: Resolved($"{fact}: the record's {held} and the finding's {date} together give {combined}")),
            Specificity.BoundOverlap.Disjoint => Contradiction(claim),
            _ => new HeldDate(HeldOutcome.Keep,
                Decision: Open($"{fact}: cannot tell how the finding's {date} narrows the record's {held}; the record's date is kept, check it")),
        };
    }

    static HeldDate JudgeAgainstMoreSpecificHeld(HeldDateClaim claim, string held, string date)
    {
        if (!Specificity.IsApproximate(date) || Specificity.Fits(date, held)) return new HeldDate(HeldOutcome.Keep);
        if (Specificity.IsBound(date)) return Contradiction(claim);
        return new HeldDate(HeldOutcome.Skip, Decision: Open(
            $"{claim.Fact}: the finding's {date} is more than a year from the record's {held}, so nothing was drafted for it; check it, then cite or replace the record's date"));
    }

    static HeldDate JudgeAgainstLessSpecificHeld(HeldDateClaim claim, string held, string date)
    {
        if (Specificity.IsBound(held)) return Contradiction(claim);
        if (Specificity.IsSoft(held))
            return new HeldDate(HeldOutcome.Write, Decision: Open(
                $"{claim.Fact}: the record's {held} is replaced with {date}, more than a year from it; check that both describe the same event"));
        if (!Specificity.Consistent(held, date)) return Contradiction(claim);
        return new HeldDate(HeldOutcome.Write);
    }

    // A record's value gives way only when uncited or graded below the finding; an ungraded citation holds it.
    static HeldDate Contradiction(HeldDateClaim claim)
    {
        var held = claim.Held!;
        var grades = held.Citations.Select(c => c.Quay).ToList();
        string standing = grades.Count == 0 ? "uncited" : grades.All(g => g is not null) ? $"cited at QUAY {grades.Max()}" : "cited without a grade";
        bool givesWay = grades.Count == 0 || grades.All(g => g is not null) && grades.Max() < claim.Quay;
        return givesWay
            ? new HeldDate(HeldOutcome.Write, Replaces: true, Decision: Resolved(
                $"{claim.Fact}: the record's {held.Date} does not fit {claim.Date} and is {standing}, below the finding's QUAY {claim.Quay}, so it is replaced"
                + (grades.Count == 0 ? "" : " and its citations removed")))
            : new HeldDate(HeldOutcome.Contested, Decision: Open(
                $"{claim.Fact}: the record's {held.Date} ({standing}; {DescribeCitations(held.Citations)}) does not fit {claim.Date} " +
                $"({string.Join(", ", claim.Findings)}, QUAY {claim.Quay}); the record's date was kept"));
    }

    static string DescribeCitations(IEnumerable<ExistingCitation> citations) =>
        "cited to " + string.Join(", ", citations.Select(c =>
            $"{c.Source}{(c.Page is null ? "" : $" \"{c.Page}\"")} {(c.Quay is { } q ? $"QUAY {q}" : "ungraded")}"));

    static DraftDecision Resolved(string detail) => new(DraftDecisionKinds.Resolved, detail, []);

    static DraftDecision Open(string detail) => new(DraftDecisionKinds.Open, detail, []);
}
