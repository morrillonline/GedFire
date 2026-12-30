using System.Text.Json;

namespace GedCore.Apply;

/// <summary>One step down from a record; <see cref="Value"/> picks among structures of one tag.</summary>
public sealed record PathStep(string Tag, string? Value)
{
    internal static IReadOnlyList<PathStep> ReadList(JsonElement el) =>
        el.TryGetProperty("path", out var path)
            ? [.. path.EnumerateArray().Select(s => new PathStep(JsonRead.Req(s, "tag", "path"), JsonRead.Str(s, "value")))]
            : [];

    public override string ToString() => Value is null ? Tag : $"{Tag} \"{Value}\"";
}
