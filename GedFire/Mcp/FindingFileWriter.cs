using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// Writes finding files and correlation edits as indented JSON that keeps the
// characters people's names are written in. The caller's meta is written
// back byte-for-byte as read, and a batch of finding files is replaced all
// or none: each is staged beside its target first, so a failure part-way
// leaves every file as it was.
// ---------------------------------------------------------------------------

/// <summary>One finding file as read: its content to edit, the exact text of its meta, how its lines end, and what follows its last brace.</summary>
public sealed record FindingFileText(string Path, JsonObject Content, string? MetaText, string NewLine, string Trailing)
{
    public static FindingFileText Read(string fullPath)
    {
        string text = File.ReadAllText(fullPath);
        using var document = JsonDocument.Parse(text);
        string? meta = document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(FindingFileWriter.Meta, out var slot)
            ? slot.GetRawText()
            : null;
        return new FindingFileText(
            fullPath, JsonNode.Parse(text)!.AsObject(), meta, text.Contains("\r\n") ? "\r\n" : "\n", text[(text.LastIndexOf('}') + 1)..]);
    }

    public byte[] Serialize() => FindingFileWriter.Serialize(Content, MetaText, NewLine, Trailing);
}

public static class FindingFileWriter
{
    public const string Meta = "meta";
    const string StagedSuffix = ".gedfire-staged";
    const string BackupSuffix = ".gedfire-backup";

    /// <param name="metaText">The exact text meta was read as; written in its place unchanged.</param>
    /// <param name="trailing">What follows the closing brace, such as the file's final line break.</param>
    public static byte[] Serialize(JsonObject content, string? metaText = null, string newLine = "\n", string trailing = "\n")
    {
        using var stream = new MemoryStream();
        var options = new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, NewLine = newLine };
        using (var writer = new Utf8JsonWriter(stream, options))
        {
            writer.WriteStartObject();
            foreach (var (key, value) in content)
            {
                writer.WritePropertyName(key);
                if (key == Meta && metaText is not null) writer.WriteRawValue(metaText, skipInputValidation: true);
                else if (value is null) writer.WriteNullValue();
                else value.WriteTo(writer);
            }
            writer.WriteEndObject();
        }
        stream.Write(Encoding.UTF8.GetBytes(trailing));
        return stream.ToArray();
    }

    /// <summary>Replaces every file, or none; null on success, else why nothing was written.</summary>
    public static string? ReplaceAll(IReadOnlyList<(string Path, byte[] Bytes)> files)
    {
        var staged = new List<string>();
        try
        {
            foreach (var (path, bytes) in files)
            {
                File.WriteAllBytes(path + StagedSuffix, bytes);
                staged.Add(path + StagedSuffix);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Delete(staged);
            return $"Could not stage the edited findings, so none was written: {ex.Message}";
        }
        return Swap(files.Select(f => f.Path).ToList());
    }

    static string? Swap(List<string> paths)
    {
        var replaced = new List<string>();
        try
        {
            foreach (string path in paths)
            {
                File.Replace(path + StagedSuffix, path, path + BackupSuffix);
                replaced.Add(path);
            }
            Delete(paths.Select(p => p + BackupSuffix));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var unrestored = replaced.Where(path => !TryRestore(path)).ToList();
            Delete(paths.Select(p => p + StagedSuffix));
            return unrestored.Count == 0
                ? $"Could not replace the findings, so each was restored as it was: {ex.Message}"
                : $"Could not replace the findings ({ex.Message}), and these could not be restored, so each holds the edit; " +
                  $"its earlier content is in the file beside it ending {BackupSuffix}: {string.Join(", ", unrestored)}";
        }
    }

    static bool TryRestore(string path)
    {
        try
        {
            File.Replace(path + BackupSuffix, path, null);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    static void Delete(IEnumerable<string> paths)
    {
        foreach (string path in paths)
            try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
