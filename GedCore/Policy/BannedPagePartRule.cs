using System.Text.RegularExpressions;

namespace GedCore.Policy;

/// <summary>A deleteCitationPagePart removes only a part of a page that the policy bans: a phrase or a pattern is in it.</summary>
internal sealed class BannedPagePartRule(IReadOnlyList<string> phrases, IReadOnlyList<Regex> patterns) : IPolicyRule
{
    public IEnumerable<string> Check(IReadOnlyList<PolicyItem> items, GedCore.Drafting.IRecordHistory document) =>
        from item in items
        from op in item.Ops
        where OpJson.String(op, "op") == "deleteCitationPagePart" && OpJson.String(op, "part") is { } part && !Banned(part)
        select $"item {item.Number}: deleteCitationPagePart removes \"{OpJson.String(op, "part")}\" from a page, " +
               "and the policy bans nothing in it; only a banned part of a page is removed";

    bool Banned(string part) =>
        phrases.Any(p => part.Contains(p, StringComparison.OrdinalIgnoreCase)) || patterns.Any(p => p.IsMatch(part));
}
