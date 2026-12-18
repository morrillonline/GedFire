using System.Text.Json;
using GedCore.Validate.Evidence;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// check_plausibility's findingPaths: the finding files a changeset was drafted
// from, read and checked exactly as draft_changeset reads them, kept only for
// what the evidence checks compare: each finding's id, extract and record.
// ---------------------------------------------------------------------------

public static class EvidenceFindingFiles
{
    /// <summary>The findings the files hold, each inside <paramref name="toolPaths"/>; null with no error when <paramref name="paths"/> is absent.</summary>
    public static bool TryLoad(JsonElement paths, ToolPaths toolPaths, out IReadOnlyList<EvidenceFinding>? findings, out string? error)
    {
        findings = null;
        error = null;
        if (paths.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return true;
        if (!ToolArguments.TryReadOptionalStringList(paths, "findingPaths", out var names, out error)) return false;

        if (!toolPaths.TryReadAll(names, "findingPaths", out var fullPaths, out error)) return false;

        var files = fullPaths.Select(FindingFileReader.ReadPath).ToList();
        var errors = files.SelectMany(f => FindingFileLoader.ForDrafting(f).Errors).ToList();
        if (errors.Count > 0)
        {
            error = $"findingPaths: {string.Join(" ", errors)}";
            return false;
        }

        findings = [.. files.Select(f => new EvidenceFinding(f.Draft!.Id, f.Draft.Extract, f.Record is { } record ? FindingRecord.Read(record) : null))];
        return true;
    }
}
