using System.Text.RegularExpressions;

namespace GedCore.Policy;

/// <summary>Published prose (note text, citation pages and commentary) must not contain banned phrases or patterns.</summary>
internal sealed class BannedProseRule(IReadOnlyList<string> phrases, IReadOnlyList<Regex> patterns) : IPolicyRule
{
    public IEnumerable<string> Check(IReadOnlyList<PolicyItem> items, GedCore.Drafting.IRecordHistory document) =>
        items.SelectMany(item => ProseFields(item).SelectMany(field => Violations(item.Number, field)));

    IEnumerable<string> Violations(int item, (string Kind, string Text) field)
    {
        foreach (string phrase in phrases)
            if (field.Text.Contains(phrase, StringComparison.OrdinalIgnoreCase))
                yield return $"item {item}: {field.Kind} contains banned phrase \"{phrase.Trim()}\": \"{Excerpt(field.Text)}\"";

        foreach (var pattern in patterns)
            if (pattern.Match(field.Text) is { Success: true } hit)
                yield return $"item {item}: {field.Kind} contains \"{hit.Value}\", which matches banned pattern /{pattern}/";
    }

    static string Excerpt(string text) => text.Length <= 70 ? text : text[..70] + "…";

    static IEnumerable<(string Kind, string Text)> ProseFields(PolicyItem item)
    {
        foreach (var node in item.Ops.Concat(item.People).SelectMany(OpJson.Objects))
        {
            if (OpJson.String(node, "op") == "createOrUpdateNote" && OpJson.String(node, "text") is { } text)
                yield return ("note text", text);
            foreach (string field in new[] { "familyNote", "survivorNote" })
                if (OpJson.String(node, field) is { } note)
                    yield return ("note text", note);
            if (OpJson.String(node, "source") is not null && OpJson.String(node, "page") is { } page)
                yield return ("citation page", OpJson.String(node, "op") == "deleteCitationPagePart" ? PageLeft(page, OpJson.String(node, "part")) : page);
            if (OpJson.String(node, "op") is null && OpJson.String(node, "commentary") is { } commentary)
                yield return ("citation commentary", commentary);
        }
    }

    // The page a deleteCitationPagePart leaves: what the file will hold, not the held page it rewrites.
    static string PageLeft(string page, string? part)
    {
        int at = string.IsNullOrEmpty(part) ? -1 : page.IndexOf(part, StringComparison.Ordinal);
        return at < 0 ? page : page.Remove(at, part!.Length);
    }
}
