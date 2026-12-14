using System.Text.RegularExpressions;
using GedCore.Ged70;

namespace GedCore.Apply;

/// <summary>
/// The checks a GEDCOM is put through after it is serialized and before it may replace the file on disk: a byte-stable
/// round trip, every pointer resolving, record counts moving by exactly the expected deltas, and every source the run
/// created and meant to cite actually cited.
/// </summary>
internal static class OutputVerifier
{
    private static readonly Regex PointerPayload = new(@"^@[A-Za-z0-9_]+@$", RegexOptions.Compiled);

    public static void Verify(byte[] newBytes, Dictionary<string, int> beforeCounts,
                              Dictionary<string, int> expectedDeltas,
                              IEnumerable<string> createdCitedSourceXrefs, List<string> errors)
    {
        var reparsed = Ged70Parser.Read(new MemoryStream(newBytes));

        var ms = new MemoryStream();
        Ged70Formatter.Write(reparsed, ms);
        if (!ms.ToArray().SequenceEqual(newBytes))
            errors.Add("round-trip serialization is not byte-stable");

        var defined = new HashSet<string>(reparsed.ByXref.Keys, StringComparer.Ordinal) { GedRecord.VoidPointer };
        foreach (var root in reparsed.Records)
            VerifyPointers(root, defined, errors);

        var afterCounts = CountRecords(reparsed);
        foreach (var tag in beforeCounts.Keys.Union(afterCounts.Keys))
        {
            int delta = afterCounts.GetValueOrDefault(tag) - beforeCounts.GetValueOrDefault(tag);
            int expected = expectedDeltas.GetValueOrDefault(tag);
            if (delta != expected)
                errors.Add($"record count {tag}: expected {expected:+0;-0;+0}, got {delta:+0;-0;+0}");
        }

        // Only records the run created are checked: an orphan the file already carried is not this run's to fail on.
        foreach (var xref in createdCitedSourceXrefs)
        {
            if (!reparsed.ByXref.ContainsKey(xref)) continue;   // deleted later in the same run
            if (SourceCitations.Count(reparsed.Records, xref) == 0)
                errors.Add($"orphan source {xref}: created with no citation anywhere in the file");
        }
    }

    public static Dictionary<string, int> CountRecords(GedDocument doc)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var rec in doc.Records)
            counts[rec.Tag] = counts.GetValueOrDefault(rec.Tag) + 1;
        return counts;
    }

    private static void VerifyPointers(GedRecord rec, HashSet<string> defined, List<string> errors)
    {
        if (rec.Level > 0 && PointerPayload.IsMatch(rec.Value) && !defined.Contains(rec.Value))
            errors.Add($"dangling pointer {rec.Value} under {rec.Tag}");
        foreach (var child in rec.Children)
            VerifyPointers(child, defined, errors);
    }
}
