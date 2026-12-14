using System.Text.Json.Nodes;
using GedFire.Match;

namespace GedFire.Correlation;

/// <summary>
/// Drafts the identity argument from match_record's own evidence: the target candidate's anchors unchanged; one exclusion
/// per rival (a ranked candidate other than the target who bears the record's given name or scores at least the runner-up's
/// score) that a contradiction excludes, or that a different given name excludes at the runner-up's score or above; and,
/// with <paramref name="surveyYears"/>, each same-name survey row a contradiction excludes that is the match's kin or that
/// close to the event. A rival of the record's given name that nothing contradicts is left to the agent as a to-do.
/// </summary>
public sealed class ArgumentDrafter(int? surveyYears)
{
    public const string SameGivenName = "same";
    public const string NearGivenName = "near";

    public void Draft(CorrelationFinding finding, RecordMatchResult match, RecordPersonMatch focus, CorrelationDraftEntry entry)
    {
        var exclusions = Exclusions(finding.Target, focus, entry);
        var anchors = focus.Candidates.FirstOrDefault(c => c.Xref == finding.Target)?.Anchors ?? [];
        var argument = new JsonObject
        {
            ["anchors"] = new JsonArray([.. anchors.Select(a => (JsonNode)new JsonObject { ["class"] = a.Class, ["text"] = a.Text })]),
            ["identity"] = Identity(match, focus, exclusions),
        };
        if (exclusions.Count > 0) argument["exclusions"] = new JsonArray([.. exclusions.Select(e => (JsonNode)e.ToJson())]);
        entry.Argument = argument;
        entry.Exclusions = exclusions.Count;
        entry.Verdict = Mcp.FindingFile.MatchVerdict;
    }

    List<Exclusion> Exclusions(string target, RecordPersonMatch focus, CorrelationDraftEntry entry)
    {
        double runnerUp = focus.RunnerUpScore ?? 0;
        var exclusions = new List<Exclusion>();
        foreach (var rival in focus.Candidates.Where(c => c.Xref != target && (c.GivenName == SameGivenName || c.Score >= runnerUp)))
        {
            if (rival.Contradictions.Count > 0) exclusions.Add(new Exclusion(rival.Xref, rival.Name, rival.Contradictions[0], null));
            else if (rival.Score < runnerUp) continue;
            else if (rival.GivenName == NearGivenName)
                exclusions.Add(new Exclusion(rival.Xref, rival.Name, null, $"A different given name: the record says {focus.Name}."));
            else entry.Todo(TodoCodes.UnexcludedRival,
                $"write a fact exclusion for {rival.Name} {rival.Xref} (score {PlaceholderBinder.Score(rival.Score)}): match_record finds nothing in the record that contradicts him.");
        }
        if (surveyYears is not int years) return exclusions;

        var excluded = new HashSet<string>(exclusions.Select(e => e.Xref).Append(target), StringComparer.Ordinal);
        foreach (var row in focus.SameNameSurvey.Where(r => r.GivenName == SameGivenName && r.Contradictions.Count > 0
                     && (r.KinOfMatch is not null || r.YearsFromEvent <= years)))
            if (excluded.Add(row.Xref)) exclusions.Add(new Exclusion(row.Xref, row.Name, row.Contradictions[0], null));
        return exclusions;
    }

    static string Identity(RecordMatchResult match, RecordPersonMatch focus, IReadOnlyList<Exclusion> exclusions)
    {
        int persons = match.Persons.Count;
        string confident = focus.ConfidentMatchXref is { } xref ? $" for {xref} at {PlaceholderBinder.Score(focus.ConfidentMatchScore)}" : "";
        string runnerUp = focus.RunnerUpXref is { } rival ? $", runner-up {rival} at {PlaceholderBinder.Score(focus.RunnerUpScore)}" : "";
        string excluded = exclusions.Count == 0 ? ""
            : "; exclusions: " + string.Join(", ", exclusions.GroupBy(e => e.Kind).Select(g => $"{g.Count()} {g.Key}"));
        return $"match_record surveyed the record's {persons} {(persons == 1 ? "person" : "persons")}: " +
               $"{focus.Name} ({focus.Role ?? "subject"}) is {focus.Verdict}{confident}{runnerUp}, " +
               $"with {focus.SameNameSurvey.Count} same-name {(focus.SameNameSurvey.Count == 1 ? "person" : "people")} surveyed{excluded}.";
    }

    sealed record Exclusion(string Xref, string Name, RecordContradiction? Contradiction, string? Fact)
    {
        public string Kind => Contradiction?.Field ?? "given name";

        public JsonObject ToJson()
        {
            var json = new JsonObject { ["xref"] = Xref, ["name"] = Name };
            if (Contradiction is { } c) json["contradiction"] = new JsonObject { ["field"] = c.Field, ["record"] = c.Record, ["tree"] = c.Tree };
            else json["fact"] = Fact;
            return json;
        }
    }
}
