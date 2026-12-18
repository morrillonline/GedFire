using System.Text.Json;
using GedFire.TargetSelection;

namespace GedFire.Mcp;

/// <summary>Reads belowQuay, by which select_targets in xrefs mode and research_brief list a fact for its grade alone.</summary>
static class BelowQuayArgument
{
    public const string Name = "belowQuay";

    /// <summary>True with <paramref name="belowQuay"/> null when the argument is absent; false with an error naming the field.</summary>
    public static bool TryRead(JsonElement element, out int? belowQuay, out string? error)
    {
        belowQuay = null;
        if (!ToolArguments.TryReadOptionalInt(element, Name, 1, EnrichRule.TopQuay, 0, out int quay, out error)) return false;
        if (quay > 0) belowQuay = quay;
        return true;
    }
}
