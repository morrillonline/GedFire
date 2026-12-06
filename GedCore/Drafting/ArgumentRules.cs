using System.Text.Json.Nodes;

namespace GedCore.Drafting;

/// <summary>
/// The identity-argument rules that need more than the argument itself: name, place and date alone (only A4 anchors) never
/// carry a new relationship, person or family fact; and, against a document, each excluded rival is a person whose tree holds
/// exactly what the exclusion's contradiction says it holds.
/// </summary>
internal static class ArgumentRules
{
    public static IEnumerable<string> Errors(IReadOnlyList<DraftFinding> findings, IDraftLookup? lookup)
    {
        for (int f = 0; f < findings.Count; f++)
        {
            if (findings[f].Argument is not { } argument) continue;
            string path = $"findings[{f}].argument";
            if (OnlyNameAnchors(argument) && AddsStructure(findings[f], lookup) is { } added)
                yield return $"{path}: every anchor is A4 (name, place and date alone), which cannot carry {added}; " +
                             "give an A1, A2 or A3 anchor, or draft only facts on the person.";
            if (lookup is null) continue;
            foreach (string error in ExclusionErrors(argument, path, lookup)) yield return error;
        }
    }

    // A string anchor has no class, so only an argument of object anchors, all A4, rests on the name alone.
    static bool OnlyNameAnchors(JsonObject argument) =>
        argument["anchors"] is JsonArray { Count: > 0 } anchors
        && anchors.All(a => a is JsonObject anchor && string.Equals((string?)anchor["class"], "A4", StringComparison.Ordinal));

    // A family fact on a new family needs the relation that creates it, so only a held family is looked up.
    static string? AddsStructure(DraftFinding finding, IDraftLookup? lookup)
    {
        if (finding.Relations.Count > 0) return "a relationship";
        if (finding.People.Count > 0) return "a new person";
        return finding.Facts.Any(fact => lookup?.IsFamily(fact.Record) == true) ? "a fact on a family" : null;
    }

    static IEnumerable<string> ExclusionErrors(JsonObject argument, string path, IDraftLookup lookup)
    {
        if (argument["exclusions"] is not JsonArray exclusions) yield break;
        for (int i = 0; i < exclusions.Count; i++)
        {
            if (exclusions[i] is not JsonObject exclusion || (string?)exclusion["xref"] is not { } xref) continue;
            string at = $"{path}.exclusions[{i}]";
            if (lookup.HasRecord(xref) == false || lookup.HasRecord(xref) == true && !lookup.HasPerson(xref))
            {
                yield return $"{at}.xref {xref} is not a person in the document.";
                continue;
            }
            if (exclusion["contradiction"] is not JsonObject contradiction) continue;
            string field = (string?)contradiction["field"] ?? "";
            string given = (string?)contradiction["tree"] ?? "";
            if (lookup.ContradictionValue(xref, field) is { } held && held.Value != given)
                yield return $"{at}.contradiction.tree \"{given}\" does not match the tree, which holds " +
                             $"{(held.Value is null ? "no value" : $"\"{held.Value}\"")} for {xref} {field}; copy the contradiction from match_record again.";
        }
    }
}
