using System.Text;

namespace GedCore.Proposals;

/// <summary>
/// What a changeset removes or changes of what the tree holds: each thing as it is and will be, where its citations go,
/// the operations that touch it, and the records and reasons they rest on.
/// </summary>
internal static class RemovalsSection
{
    public static void Write(SectionContext context, IReadOnlyList<TreeLoss> losses, StringBuilder markdown)
    {
        if (losses.Count == 0) return;
        markdown.AppendLine("### Removed or changed").AppendLine();
        foreach (var loss in losses)
        {
            var claims = context.Changeset.Claims.Where(c => Makes(c, loss)).ToList();
            markdown.AppendLine($"- **{Named(context, loss.Record)}**, {loss.Tag}{(claims.Count > 0 ? $" ({ClaimsSection.Ranges(claims)})" : "")}");
            markdown.AppendLine($"  - Now: {EntryText.OneLine(loss.Now)}");
            markdown.AppendLine($"  - After: {(loss.After is { } after ? EntryText.OneLine(after) : "removed")}");
            foreach (var citation in loss.Citations)
                markdown.AppendLine($"  - Citation {EntryText.OneLine(citation.Was)}: {EntryText.OneLine(citation.Fate)}");
            markdown.AppendLine($"  - {Basis(context, claims)}");
        }
        markdown.AppendLine();
    }

    // The ops that name the record, or what the structure points to, and could reach a structure with this tag.
    static bool Makes(ProposalClaim claim, TreeLoss loss)
    {
        var named = claim.Op.EnumerateObject().Select(p => p.Value)
            .Where(v => v.ValueKind == System.Text.Json.JsonValueKind.String).Select(v => v.GetString()!).ToHashSet(StringComparer.Ordinal);
        if (!named.Contains(loss.Record) && !loss.Pointers.Any(named.Contains)) return false;
        if (claim.Tag is { } tag) return tag == loss.Tag;
        return !claim.Kind.EndsWith("Note", StringComparison.Ordinal) || loss.Tag is "NOTE" or "SNOTE";
    }

    static string Basis(SectionContext context, IReadOnlyList<ProposalClaim> claims)
    {
        var rows = claims.SelectMany(c => c.FindingIds.Concat(c.Citations.SelectMany(x => Json.Strings(x.Citation, "findings"))))
            .Distinct()
            .Where(context.Changeset.Findings.ContainsKey)
            .Select(id => (Id: id, Row: context.Changeset.Findings[id]))
            .ToList();
        if (rows.Count == 0) return "Rests on no finding.";
        var reasons = rows.SelectMany(r => Json.Strings(r.Row, "corrections")).ToList();
        return $"Rests on: {string.Join(", ", rows.Select(r => context.Cite(r.Id, r.Row)))}"
            + (reasons.Count > 0 ? $". Reason: {string.Join("; ", reasons.Select(EntryText.OneLine))}" : "");
    }

    static string Named(SectionContext context, string xref) =>
        context.NameOf(xref) is { } name ? $"{name} ({xref})" : xref;
}
