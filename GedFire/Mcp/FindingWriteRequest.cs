using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore.Drafting;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// A new finding file validate_finding writes. Its id is a pure function of the
// record it reads (site and record key; for a dead end, the search), the file
// is only ever created, never replaced, and the caller's meta is written
// exactly as given.
// ---------------------------------------------------------------------------

public sealed record FindingWriteRequest(string Folder, string Site, string RecordKey, JsonElement Finding)
{
    public string Id { get; } = IdFor(Site, RecordKey);

    public string Path => System.IO.Path.Combine(Folder, Id + ".json");

    /// <summary>"F-" and the first 12 hex digits of sha1(site|recordKey).</summary>
    public static string IdFor(string site, string recordKey) =>
        "F-" + Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(site + "|" + recordKey)))[..12];

    /// <summary>
    /// Reads the write argument; its folder must be one <paramref name="paths"/> lets a tool write into.
    /// </summary>
    public static bool TryRead(JsonElement write, ToolPaths paths, out FindingWriteRequest? request, out string? error)
    {
        request = null;
        if (write.ValueKind != JsonValueKind.Object)
        {
            error = "write must be an object with folder, site, recordKey (none for a dead end) and finding.";
            return false;
        }
        if (!TryReadText(write, "folder", out string folder, out error)
            || !TryReadText(write, "site", out string site, out error)
            || !TryReadFinding(write, out var finding, out error)
            || !TryReadRecordKey(write, finding, out string recordKey, out error))
            return false;

        if (!paths.TryWriteFolder(folder, "write.folder", out string fullFolder, out error)) return false;
        if (!Directory.Exists(fullFolder))
        {
            error = $"write.folder {fullFolder} is not an existing folder.";
            return false;
        }
        var read = new FindingWriteRequest(fullFolder, site, recordKey, finding);
        if (!paths.TryWrite(read.Path, "write.folder", out _, out error)) return false;
        request = read;
        return true;
    }

    /// <summary>The file's bytes: the finding with its draft.id first in the draft, and meta as given.</summary>
    public byte[] Serialize()
    {
        var content = JsonNode.Parse(Finding.GetRawText())!.AsObject();
        if (content["draft"] is JsonObject draft) content["draft"] = WithId(draft);
        string? metaText = Finding.TryGetProperty(FindingFileWriter.Meta, out var meta) ? meta.GetRawText() : null;
        return FindingFileWriter.Serialize(content, metaText);
    }

    /// <summary>Creates the file; null on success, else why nothing was written.</summary>
    public string? TryCreate(byte[] bytes)
    {
        try
        {
            using var stream = new FileStream(Path, FileMode.CreateNew, FileAccess.Write);
            stream.Write(bytes);
            return null;
        }
        catch (IOException) when (File.Exists(Path))
        {
            return AlreadyWritten;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return $"Could not write {Path}: {ex.Message}";
        }
    }

    public string AlreadyWritten => $"{Path} already exists: a finding of this record, or a dead end of this search, is already written, and is never replaced.";

    JsonObject WithId(JsonObject draft)
    {
        var ordered = new JsonObject { ["id"] = Id };
        foreach (string key in draft.Select(p => p.Key).ToList())
        {
            var value = draft[key];
            draft.Remove(key);
            ordered[key] = value;
        }
        return ordered;
    }

    // A dead end reads no record: its key is the search, computed so the same search is never written twice.
    static bool TryReadRecordKey(JsonElement write, JsonElement finding, out string recordKey, out string? error)
    {
        var draft = finding.TryGetProperty("draft", out var given) ? given : default;
        if (!DraftFindingReader.IsDeadEnd(draft)) return TryReadText(write, "recordKey", out recordKey, out error);

        recordKey = DeadEndKey.Of(draft);
        error = write.TryGetProperty("recordKey", out _)
            ? "write.recordKey is computed for a dead end, from its source.name, search.query and search.filters; leave it out."
            : null;
        return error is null;
    }

    static bool TryReadText(JsonElement write, string field, out string value, out string? error)
    {
        value = "";
        error = null;
        if (write.TryGetProperty(field, out var element) && element.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(element.GetString()))
        {
            value = element.GetString()!;
            return true;
        }
        error = $"write.{field} must be a non-empty string.";
        return false;
    }

    static bool TryReadFinding(JsonElement write, out JsonElement finding, out string? error)
    {
        error = null;
        if (!write.TryGetProperty("finding", out finding) || finding.ValueKind != JsonValueKind.Object)
            error = "write.finding must be a finding-file object.";
        else if (finding.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.Object && draft.TryGetProperty("id", out _))
            error = "write.finding.draft.id is GedFire's, made from site and recordKey; leave it out.";
        else if (finding.TryGetProperty(ConsumedMark.Key, out _))
            error = "write.finding.consumed is apply_changeset's: only an apply records that a finding was consumed; leave it out.";
        return error is null;
    }
}
