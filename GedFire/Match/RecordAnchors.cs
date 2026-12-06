namespace GedFire.Match;

/// <summary>One fact the record states that ties a candidate to people already identified: its class and the sentence.</summary>
public sealed record RecordAnchor(string Class, string Text);

/// <summary>
/// The anchors a record gives a candidate, read only from the candidate's matched kin and who each record person was
/// matched to. A1: a stated relative who is matched to the very tree relative the candidate has. A2: two or more of them,
/// so the household maps onto the candidate's family. A3: a stated spouse who agrees in name with the candidate's spouse
/// but was matched to no one. Name, place and date alone (A4) are what the candidate's score measures, so never an anchor.
/// </summary>
public static class RecordAnchors
{
    /// <param name="chosen">Each record person's chosen xref, by index: the person it is bound or matched to; null when none.</param>
    public static IReadOnlyList<RecordAnchor> For(IReadOnlyList<RecordKinMatch> matchedKin, Func<int, string?> chosen)
    {
        var matched = matchedKin.Where(k => k.RecordIndex is int i && chosen(i) == k.TreeXref).ToList();
        var anchors = matched.Select(k => new RecordAnchor("A1",
            $"The record names {k.RecordName} as {k.Relation}; {k.RecordName} is {Who(k)}, the candidate's {k.Relation} in the tree.")).ToList();
        if (matched.Count >= 2)
            anchors.Add(new RecordAnchor("A2", $"The record's household maps onto the candidate's tree family: {string.Join(", ", matched.Select(Who))}."));
        anchors.AddRange(matchedKin
            .Where(k => k.Relation == "spouse" && k.RecordIndex is int i && chosen(i) is null)
            .Select(k => new RecordAnchor("A3", $"The record's spouse {k.RecordName} agrees in name with {Who(k)}, the candidate's spouse in the tree.")));
        return anchors;
    }

    static string Who(RecordKinMatch kin) => $"{kin.TreeName} ({kin.TreeXref})";
}
