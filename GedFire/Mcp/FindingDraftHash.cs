using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The hash of what determines a changeset in a finding: its draft and its
// argument, never its meta, which changes as the caller's work proceeds. A
// review lock records the hash when a changeset is drafted and refuses the
// changeset once a finding's hash differs. The text hashed is the compact
// JSON {"draft":…,"argument":…} exactly as JavaScript's JSON.stringify writes
// the parsed values, so a lock kept by a script computes the same hash.
// ---------------------------------------------------------------------------

public static partial class FindingDraftHash
{
    /// <summary>The hash of a finding file's draft and argument; null when the bytes are not a JSON object.</summary>
    public static string? OfFile(byte[] bytes)
    {
        try
        {
            using var document = JsonDocument.Parse(bytes.AsMemory(HasBom(bytes) ? 3 : 0));
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object ? Of(Member(root, "draft"), Member(root, "argument")) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The hash of a findings entry given inline: the entry is its draft, and carries its argument inside.</summary>
    public static string OfEntry(JsonElement entry) => Of(entry, default);

    static string Of(JsonElement draft, JsonElement argument)
    {
        var text = new StringBuilder("{\"draft\":");
        WriteOrNull(text, draft);
        text.Append(",\"argument\":");
        WriteOrNull(text, argument);
        text.Append('}');
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    static JsonElement Member(JsonElement root, string name) => root.TryGetProperty(name, out var value) ? value : default;

    // An absent or empty slot counts as null, as the lock reads it.
    static void WriteOrNull(StringBuilder text, JsonElement value)
    {
        if (value.ValueKind is JsonValueKind.Object or JsonValueKind.Array) Write(text, value);
        else text.Append("null");
    }

    static void Write(StringBuilder text, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                text.Append('{');
                bool first = true;
                foreach (var (name, member) in Members(value))
                {
                    if (!first) text.Append(',');
                    first = false;
                    WriteString(text, name);
                    text.Append(':');
                    Write(text, member);
                }
                text.Append('}');
                break;
            case JsonValueKind.Array:
                text.Append('[');
                int index = 0;
                foreach (var item in value.EnumerateArray())
                {
                    if (index++ > 0) text.Append(',');
                    Write(text, item);
                }
                text.Append(']');
                break;
            case JsonValueKind.String:
                WriteString(text, value.GetString()!);
                break;
            case JsonValueKind.Number:
                text.Append(Number(value));
                break;
            default:
                text.Append(value.ValueKind switch { JsonValueKind.True => "true", JsonValueKind.False => "false", _ => "null" });
                break;
        }
    }

    // A repeated key keeps its first place and its last value, and keys that are array indexes come first, in order.
    static IEnumerable<(string Name, JsonElement Value)> Members(JsonElement value)
    {
        var members = new List<(string Name, JsonElement Value)>();
        foreach (var property in value.EnumerateObject())
        {
            int held = members.FindIndex(m => m.Name == property.Name);
            if (held >= 0) members[held] = (property.Name, property.Value);
            else members.Add((property.Name, property.Value));
        }
        return members.Where(m => IsIndex(m.Name)).OrderBy(m => uint.Parse(m.Name, CultureInfo.InvariantCulture))
            .Concat(members.Where(m => !IsIndex(m.Name)));
    }

    static bool IsIndex(string name) => IndexKey().IsMatch(name) && uint.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out uint index) && index < uint.MaxValue;

    static string Number(JsonElement value)
    {
        if (value.TryGetInt64(out long whole) && Math.Abs(whole) <= 9007199254740991) return whole.ToString(CultureInfo.InvariantCulture);
        return value.GetDouble().ToString("R", CultureInfo.InvariantCulture).Replace("E+", "e+").Replace("E-", "e-");
    }

    static void WriteString(StringBuilder text, string value)
    {
        text.Append('"');
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            bool pairedHigh = char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]);
            bool pairedLow = char.IsLowSurrogate(c) && i > 0 && char.IsHighSurrogate(value[i - 1]);
            if (Escape(c) is { } escaped) text.Append(escaped);
            else if (c < ' ' || char.IsSurrogate(c) && !pairedHigh && !pairedLow) text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else text.Append(c);
        }
        text.Append('"');
    }

    static string? Escape(char c) => c switch
    {
        '"' => "\\\"",
        '\\' => "\\\\",
        '\b' => "\\b",
        '\f' => "\\f",
        '\n' => "\\n",
        '\r' => "\\r",
        '\t' => "\\t",
        _ => null,
    };

    static bool HasBom(byte[] bytes) => bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

    [GeneratedRegex("^(0|[1-9][0-9]*)$")]
    private static partial Regex IndexKey();
}
