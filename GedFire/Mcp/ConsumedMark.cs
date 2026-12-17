using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The finding file's consumed slot: one entry per apply that wrote the
// finding's claims to the tree. Only apply_changeset writes it, and it
// appends an entry as text, so every other byte of the file stays as it was.
// ---------------------------------------------------------------------------

/// <summary>One apply that consumed a finding: the day, the changeset as the caller named it, and its report or null.</summary>
public sealed record ConsumedMark(string On, string Changeset, string? Report)
{
    public const string Key = "consumed";

    static readonly string[] Fields = ["on", "changeset", "report"];

    static readonly JsonSerializerOptions Escaping = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The slot's entries; each fault of its shape is added to <paramref name="errors"/>.</summary>
    public static IReadOnlyList<ConsumedMark> ReadAll(JsonElement root, string name, List<string> errors)
    {
        if (!root.TryGetProperty(Key, out var slot)) return [];
        if (slot.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{name}: consumed must be an array of {{on, changeset, report}}, written by apply_changeset.");
            return [];
        }

        var marks = new List<ConsumedMark>();
        int index = 0;
        foreach (var entry in slot.EnumerateArray())
        {
            if (Read(entry) is { } mark) marks.Add(mark);
            else errors.Add($"{name}: consumed[{index}] must be exactly {{\"on\": an ISO date such as \"2026-12-17\", \"changeset\": a path, \"report\": a path or null}}.");
            index++;
        }
        return marks;
    }

    static ConsumedMark? Read(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object || !entry.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(Fields.Order()))
            return null;
        var on = entry.GetProperty("on");
        var changeset = entry.GetProperty("changeset");
        var report = entry.GetProperty("report");
        bool valid = on.ValueKind == JsonValueKind.String && DateOnly.TryParseExact(on.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            && changeset.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(changeset.GetString())
            && (report.ValueKind == JsonValueKind.Null || report.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(report.GetString()));
        return valid ? new ConsumedMark(on.GetString()!, changeset.GetString()!, report.ValueKind == JsonValueKind.Null ? null : report.GetString()) : null;
    }

    /// <summary>
    /// <paramref name="file"/> with this entry appended to its consumed slot, which is added when absent; every other byte is
    /// kept. Null with the reason when the file is not a JSON object or its slot is not an array.
    /// </summary>
    public byte[]? AppendTo(byte[] file, out string? error)
    {
        int start = file.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        string newLine = file.AsSpan().IndexOf("\r\n"u8) >= 0 ? "\r\n" : "\n";
        string entry = $"{{ \"on\": {Quote(On)}, \"changeset\": {Quote(Changeset)}, \"report\": {(Report is null ? "null" : Quote(Report))} }}";
        try
        {
            var slot = Slot.Find(file.AsSpan(start));
            if (slot.Error is not null)
            {
                error = slot.Error;
                return null;
            }
            string inserted = slot.ArrayEnd < 0
                ? $"{(slot.ObjectEmpty ? "" : ",")}{newLine}  \"{Key}\": [{newLine}    {entry}{newLine}  ]"
                : slot.ArrayEmpty ? $"{newLine}    {entry}{newLine}  " : $",{newLine}    {entry}";
            int at = start + TrimBack(file.AsSpan(start), slot.ArrayEnd < 0 ? slot.ObjectEnd : slot.ArrayEnd);
            int resume = slot.ArrayEnd >= 0 && slot.ArrayEmpty ? start + slot.ArrayEnd : at;
            byte[] marked = [.. file.AsSpan(0, at), .. Encoding.UTF8.GetBytes(inserted), .. file.AsSpan(resume)];
            using (JsonDocument.Parse(marked.AsMemory(start))) { }
            error = null;
            return marked;
        }
        catch (JsonException ex)
        {
            error = $"is not valid JSON: {ex.Message}";
            return null;
        }
    }

    static string Quote(string text) => JsonSerializer.Serialize(text, Escaping);

    // The position just after the last non-blank byte before position end.
    static int TrimBack(ReadOnlySpan<byte> json, int end)
    {
        while (end > 0 && json[end - 1] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n') end--;
        return end;
    }

    // Where the root object closes, and where its consumed array closes when it has one.
    readonly record struct Slot(int ObjectEnd, bool ObjectEmpty, int ArrayEnd, bool ArrayEmpty, string? Error)
    {
        public static Slot Find(ReadOnlySpan<byte> json)
        {
            var reader = new Utf8JsonReader(json);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return new Slot(-1, true, -1, true, "must hold a finding object.");
            bool objectEmpty = true, arrayEmpty = true;
            int arrayEnd = -1;
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == 0)
                    return new Slot((int)reader.TokenStartIndex, objectEmpty, arrayEnd, arrayEmpty, null);
                if (reader.TokenType != JsonTokenType.PropertyName) continue;
                objectEmpty = false;
                bool consumed = reader.ValueTextEquals(Key);
                reader.Read();
                if (!consumed)
                {
                    reader.Skip();
                    continue;
                }
                if (reader.TokenType != JsonTokenType.StartArray) return new Slot(-1, false, -1, true, "consumed must be an array.");
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    arrayEmpty = false;
                    reader.Skip();
                }
                arrayEnd = (int)reader.TokenStartIndex;
            }
            return new Slot(-1, objectEmpty, -1, true, "must hold a finding object.");
        }
    }
}
