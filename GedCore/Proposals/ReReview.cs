using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GedCore.Proposals;

/// <summary>The denied changeset a fix pass replaces: its number in the denied proposal, the ruling on it, and its claims.</summary>
internal sealed record DeniedChangeset(int Number, string Proposal, string Verdict, ParsedChangeset Changeset);

/// <summary>How a fixed changeset differs from the denied one, claim by claim, paired by what each claim is about.</summary>
internal sealed record ClaimDiff(
    IReadOnlyList<(ProposalClaim Before, ProposalClaim After)> Changed, IReadOnlyList<ProposalClaim> Added,
    IReadOnlyList<ProposalClaim> Removed, IReadOnlyList<ProposalClaim> Unchanged)
{
    public static ClaimDiff Of(IReadOnlyList<ProposalClaim> before, IReadOnlyList<ProposalClaim> after)
    {
        var old = before.ToDictionary(c => c.Key, StringComparer.Ordinal);
        var changed = new List<(ProposalClaim, ProposalClaim)>();
        var added = new List<ProposalClaim>();
        var unchanged = new List<ProposalClaim>();
        foreach (var claim in after)
        {
            if (!old.TryGetValue(claim.Key, out var prior)) added.Add(claim);
            else if (prior.Fingerprint == claim.Fingerprint) unchanged.Add(claim);
            else changed.Add((prior, claim));
        }
        var kept = after.Select(c => c.Key).ToHashSet(StringComparer.Ordinal);
        return new ClaimDiff(changed, added, [.. before.Where(c => !kept.Contains(c.Key))], unchanged);
    }

    /// <summary>The claims the fix pass shows in full: those changed and those added.</summary>
    public IReadOnlySet<ProposalClaim> Shown => Changed.Select(c => c.After).Concat(Added).ToHashSet();
}

/// <summary>
/// R6, the fix pass: each changeset that replaces a denied one opens with the denial and each claim changed, added and
/// removed. What the fix did not touch is named by number only, because the first review accepted it.
/// </summary>
internal static partial class ReReview
{
    /// <summary>The ruling on each changeset of a proposal, by number, from its Adjudication section: "- **deny 2** why".</summary>
    public static Dictionary<int, string> Verdicts(string markdown)
    {
        int at = markdown.IndexOf("## Adjudication", StringComparison.Ordinal);
        var verdicts = new Dictionary<int, string>();
        if (at < 0) return verdicts;
        foreach (Match m in Ruling().Matches(markdown[at..]))
            verdicts.TryAdd(int.Parse(m.Groups["number"].Value), m.Value.Trim().TrimStart('-', '*', ' ').Replace("**", ""));
        return verdicts;
    }

    /// <summary>The denied changeset that shares the most findings with <paramref name="changeset"/>; null when none shares one.</summary>
    public static DeniedChangeset? Origin(ParsedChangeset changeset, IReadOnlyList<DeniedChangeset> denied)
    {
        var mine = changeset.Findings.Keys.ToHashSet(StringComparer.Ordinal);
        return denied.Select(d => (Denied: d, Shared: d.Changeset.Findings.Keys.Count(mine.Contains), Total: mine.Union(d.Changeset.Findings.Keys).Count()))
            .Where(d => d.Shared > 0).OrderByDescending(d => (double)d.Shared / d.Total).ThenBy(d => d.Denied.Number)
            .Select(d => d.Denied).FirstOrDefault();
    }

    public static void Write(SectionContext context, DeniedChangeset origin, ClaimDiff diff, StringBuilder markdown)
    {
        markdown.AppendLine("### Re-review").AppendLine();
        markdown.AppendLine($"Replaces changeset {origin.Number} of {origin.Proposal}, denied: {origin.Verdict}").AppendLine();
        foreach (var (before, after) in diff.Changed)
            markdown.AppendLine($"- **Changed C{after.Number}**: {Describe(context, after)}: {Changes(context, origin, before, after)}");
        foreach (var claim in diff.Added) markdown.AppendLine($"- **Added C{claim.Number}**: {Describe(context, claim)}");
        foreach (var claim in diff.Removed)
            markdown.AppendLine($"- **Removed**: {Drafting.OpSummary.Describe(claim.Op, origin.Changeset.Declarations)}");
        markdown.AppendLine(diff.Unchanged.Count > 0
            ? $"- Unchanged since that review, accepted there: {ClaimsSection.Ranges(diff.Unchanged)}. They need no re-review."
            : "- Every claim changed.");
        markdown.AppendLine();
    }

    static string Describe(SectionContext context, ProposalClaim claim) => Drafting.OpSummary.Describe(claim.Op, context.Changeset.Declarations);

    // What changed in one claim, in words: its values, its text by sentence, then each citation (paired by source and page)
    // added, dropped, regraded or given new commentary.
    static string Changes(SectionContext context, DeniedChangeset origin, ProposalClaim before, ProposalClaim after)
    {
        var changes = new List<string>();
        foreach (string field in new[] { "date", "place", "value", "spouse", "child", "parent" })
        {
            string? from = Json.Text(before.Op, field), to = Json.Text(after.Op, field);
            if (from != to) changes.Add($"{field} \"{EntryText.Shorten(from, 80)}\" → \"{EntryText.Shorten(to, 80)}\"");
        }
        var wasText = Sentences(Json.Text(before.Op, "text"));
        var nowText = Sentences(Json.Text(after.Op, "text"));
        changes.AddRange(wasText.Where(s => !nowText.Contains(s)).Select(s => $"text removed: \"{s}\""));
        changes.AddRange(nowText.Where(s => !wasText.Contains(s)).Select(s => $"text added: \"{s}\""));

        var was = before.Citations.Where(c => !c.IsVoid).GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
        var now = after.Citations.Where(c => !c.IsVoid).GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
        foreach (var (key, citation) in now)
        {
            string refs = context.RefsOf(after, citation);
            if (!was.TryGetValue(key, out var prior)) changes.Add($"citation {refs} added");
            else
            {
                if (prior.Quay != citation.Quay) changes.Add($"{refs} QUAY {prior.Quay?.ToString() ?? "—"} → {citation.Quay?.ToString() ?? "—"}");
                if (prior.Commentary != citation.Commentary)
                    changes.Add($"{refs} commentary {(prior.Commentary is null ? "added" : citation.Commentary is null ? "removed" : "rewritten")}");
            }
        }
        foreach (var (key, citation) in was.Where(w => !now.ContainsKey(w.Key)))
            changes.Add($"citation {context.RefsOf(before, citation, origin.Changeset)} dropped");
        return changes.Count > 0 ? string.Join("; ", changes) : "op fields changed";
    }

    static string Key(ClaimCitation citation) => $"{citation.On}|{citation.Source}|{citation.Page}";

    static List<string> Sentences(string? text) =>
        [.. SentenceEnd().Split(EntryText.OneLine(text)).Select(s => s.Trim()).Where(s => s.Length > 0)];

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"^\s*[-*]\s*\**\s*(?:approve|deny)\s+(?<number>\d+)\b.*$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex Ruling();
}
