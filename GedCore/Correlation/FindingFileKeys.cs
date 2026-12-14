using System.Text.Json.Nodes;

namespace GedCore.Correlation;

/// <summary>Sets a finding file's own top-level keys, leaving the caller's meta where it stands.</summary>
public static class FindingFileKeys
{
    public const string Meta = "meta";

    /// <summary>Replaces the key in place, or adds it before meta so meta stays last when it was.</summary>
    public static void Set(JsonObject file, string key, JsonNode? value)
    {
        if (file.ContainsKey(key) || !file.ContainsKey(Meta)) file[key] = value;
        else file.Insert(file.IndexOf(Meta), key, value);
    }
}
