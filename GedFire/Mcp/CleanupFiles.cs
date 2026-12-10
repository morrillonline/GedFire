using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace GedFire.Mcp;

/// <summary>
/// Where a cleanup tool writes its changeset and, optionally, its full result; both checked before any work is done,
/// so a bad path fails cleanly up front.
/// </summary>
sealed record CleanupFiles(string OutPath, ReportRequest? Report, bool Overwrite)
{
    public static bool TryRead(
        JsonElement outPath, JsonElement reportPath, JsonElement overwrite, string gedcomPath, out CleanupFiles? files, out string? error)
    {
        files = null;
        if (!ToolArguments.TryReadOptionalString(outPath, "outPath", out string? path, out error)) return false;
        if (!ToolArguments.TryReadOptionalBool(overwrite, "overwrite", out bool replace, out error)) return false;
        if (string.IsNullOrWhiteSpace(path))
        {
            error = "outPath is required: where to write the changeset.";
            return false;
        }
        string fullOut = Path.GetFullPath(path.Trim());
        if (GedcomOverwriteGuard.Refusal(fullOut, "outPath", gedcomPath) is { } refusal)
        {
            error = refusal;
            return false;
        }
        if (File.Exists(fullOut) && !replace)
        {
            error = $"outPath {fullOut} already exists; pass overwrite: true to replace it.";
            return false;
        }
        if (!ReportFile.TryRead(reportPath, overwrite, default, gedcomPath, out var report, out error)) return false;
        if (report is not null && report.FullPath == fullOut)
        {
            error = "reportPath must differ from outPath.";
            return false;
        }

        files = new CleanupFiles(fullOut, report, replace);
        return true;
    }

    /// <summary>
    /// Writes the changeset, then the full result to the report file when one was asked for, and responds with the
    /// result; with a report file the response leaves the report out.
    /// </summary>
    /// <param name="result">The result, given where the changeset and the report were written and whether to include the report.</param>
    public CallToolResult Write(JsonObject changeset, Func<string, string?, bool, object> result)
    {
        string? written = ChangesetFileWriter.TryWrite(OutPath, ChangesetFileWriter.Serialize(changeset), Overwrite, out string? error);
        if (written is null) return CallToolResults.Error(error!);
        if (Report is null) return CallToolResults.Success(result(written, null, true), CallToolResults.JsonOptions);

        if (!ReportFile.TryWrite(result(written, Report.FullPath, true), Report, out error))
            return CallToolResults.Error($"The changeset was written to {written}, but the report was not: {error}");
        return CallToolResults.Success(result(written, Report.FullPath, false), CallToolResults.JsonOptions);
    }
}
