using System.Text.Json;
using GedFire.TargetSelection;

namespace GedFire.Mcp;

/// <summary>Reads research_brief's generations: which way to walk the tree from the person, how far, and along which surnames.</summary>
static class GenerationsArgument
{
    public const string Name = "generations";

    public const int MaxCount = 30;

    static readonly string[] Fields = ["direction", "count", "surnames"];

    /// <summary>True with <paramref name="request"/> null when the argument is absent; false with an error naming the field.</summary>
    public static bool TryRead(JsonElement element, out GenerationWalkRequest? request, out string? error)
    {
        request = null;
        error = null;
        if (element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return true;
        if (element.ValueKind != JsonValueKind.Object)
        {
            error = $"{Name} must be an object such as {{\"direction\": \"ancestors\", \"count\": 2}}, not {ToolArguments.Describe(element)}.";
            return false;
        }
        if (element.EnumerateObject().Select(p => p.Name).FirstOrDefault(n => !Fields.Contains(n)) is { } unknown)
        {
            error = $"{Name}.{unknown} is not a field; {Name} takes {string.Join(", ", Fields)}.";
            return false;
        }

        if (!TryReadDirection(element, out var direction, out error)) return false;
        if (!element.TryGetProperty("count", out var count))
        {
            error = $"{Name}.count is required: the number of generations to walk, 1 to {MaxCount}.";
            return false;
        }
        if (!ToolArguments.TryReadOptionalInt(count, $"{Name}.count", 1, MaxCount, 1, out int generations, out error)) return false;
        var surnames = element.TryGetProperty("surnames", out var given) ? given : default;
        if (!ToolArguments.TryReadOptionalStringList(surnames, $"{Name}.surnames", out var names, out error)) return false;

        request = new GenerationWalkRequest(direction, generations, names);
        return true;
    }

    static bool TryReadDirection(JsonElement element, out WalkDirection direction, out string? error)
    {
        direction = default;
        error = null;
        string? text = element.TryGetProperty("direction", out var given) && given.ValueKind == JsonValueKind.String ? given.GetString() : null;
        switch (text)
        {
            case "ancestors": direction = WalkDirection.Ancestors; return true;
            case "descendants": direction = WalkDirection.Descendants; return true;
            default:
                error = $"{Name}.direction is required: \"ancestors\" or \"descendants\".";
                return false;
        }
    }
}
