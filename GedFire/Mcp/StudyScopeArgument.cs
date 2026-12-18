using System.Text.Json;
using GedFire.TargetSelection;

namespace GedFire.Mcp;

/// <summary>
/// Reads a study's scope: studySurnames, by which select_targets, research_brief, validate_changeset and price_cards take a
/// surname study's scope, or scopeXrefs, by which select_targets and research_brief take the people of a study that names them.
/// </summary>
static class StudyScopeArgument
{
    public const string Name = "studySurnames";

    public const string PeopleName = "scopeXrefs";

    /// <summary>Most people a scope may list: a descendant study's whole line, spouses included.</summary>
    public const int MaxPeople = 5000;

    /// <summary>True with <paramref name="scope"/> null when the argument is absent; false with an error naming the field.</summary>
    public static bool TryRead(JsonElement element, out ICardScope? scope, out string? error)
    {
        scope = null;
        if (!ToolArguments.TryReadOptionalStringList(element, Name, out var surnames, out error)) return false;
        if (element.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return true;
        if (surnames.Count == 0)
        {
            error = $"{Name} must list at least one surname such as [\"Ashworth\"]; omit it to deal with no study scope.";
            return false;
        }

        scope = new StudyScope(surnames);
        return true;
    }

    /// <summary>The scope studySurnames or scopeXrefs gives, null when neither is given; giving both is refused.</summary>
    public static bool TryReadEither(JsonElement surnames, JsonElement people, out ICardScope? scope, out string? error)
    {
        if (!TryRead(surnames, out scope, out error)) return false;
        if (people.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return true;
        if (scope is not null)
        {
            error = $"give {Name} or {PeopleName}, not both: a study is scoped by its surnames or by its people.";
            return false;
        }
        if (!ToolArguments.TryReadXrefList(people, PeopleName, MaxPeople, out var xrefs, out error)) return false;

        scope = new PeopleScope(xrefs);
        return true;
    }
}
