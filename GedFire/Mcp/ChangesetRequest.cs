using GedCore;
using GedCore.Apply;
using GedCore.Ged70;
using ModelContextProtocol.Protocol;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// A changeset file and item selection as the changeset tools receive them,
// loaded once: the raw JSON (for policy checks), the parsed changeset, and
// the selected item numbers. Every rejection is the tool's error result.
// ---------------------------------------------------------------------------

sealed record ChangesetRequest(string Json, Changeset Changeset, int[] ItemNumbers)
{
    /// <param name="fullPath">The changeset file, already resolved by <see cref="ToolPaths"/>.</param>
    /// <param name="gedcomPath">The tree any handle in the changeset was read from.</param>
    public static bool TryLoad(string fullPath, string gedcomPath, string items, out ChangesetRequest? request, out CallToolResult? error)
    {
        bool loaded = TryRead(fullPath, gedcomPath, items, out request, out string? message);
        error = loaded ? null : CallToolResults.Error(message!);
        return loaded;
    }

    /// <summary>The selected items of a changeset that satisfies the contract; a contract error is the refusal's message.</summary>
    public static bool TryRead(string fullPath, string gedcomPath, string items, out ChangesetRequest? request, out string? error)
    {
        request = null;
        if (!ChangesetFile.TryRead(fullPath, gedcomPath, out var file, out error)) return false;
        if (file!.Reading.Changeset is null)
        {
            error = $"{fullPath} does not satisfy the changeset contract: {string.Join("; ", file.Reading.Errors)}";
            return false;
        }
        return TrySelect(file, items, out request, out error);
    }

    public static bool TrySelect(ChangesetFile file, string items, out ChangesetRequest? request, out string? error)
    {
        request = null;
        var changeset = file.Reading.Changeset!;
        if (!ItemSelector.TryParse(items ?? "", changeset, out int[] itemNumbers, out error)) return false;
        request = new ChangesetRequest(file.Json, changeset, itemNumbers);
        return true;
    }
}

/// <summary>A changeset file as read against the contract; its changeset is null when the contract refuses it.</summary>
sealed record ChangesetFile(string Json, ChangesetReading Reading)
{
    /// <summary>False only when <paramref name="fullPath"/>, resolved by <see cref="ToolPaths"/>, names no file; a file that does not satisfy the contract is still read.</summary>
    public static bool TryRead(string fullPath, string gedcomPath, out ChangesetFile? file, out string? error)
    {
        file = null;
        if (!File.Exists(fullPath))
        {
            error = $"Changeset file not found: {fullPath}";
            return false;
        }

        file = Read(File.ReadAllText(fullPath), gedcomPath);
        error = null;
        return true;
    }

    /// <summary>A changeset's text with its handles written out, as read against the contract.</summary>
    public static ChangesetFile Read(string text, string gedcomPath)
    {
        var screened = ChangesetScreening.Read(text, () => Tree(gedcomPath));
        return screened.Errors.Count == 0
            ? new ChangesetFile(screened.Json, new ChangesetReading(screened.Changeset, []))
            : new ChangesetFile(screened.Json, new ChangesetReading(null, screened.Errors)) { Sound = screened.Changeset };
    }

    /// <summary>The ops of a refused changeset that have no fault of their own; null for one that was not refused.</summary>
    public Changeset? Sound { get; init; }

    /// <summary>
    /// Why a refused changeset is refused: its own faults, then whatever <paramref name="check"/> finds in the selected
    /// items of its sound ops, so one refusal covers every stage.
    /// </summary>
    public IReadOnlyList<string> Refusal(string items, Func<ChangesetRequest, IEnumerable<string>> check)
    {
        if (Sound is null || !ItemSelector.TryParse(items, Sound, out int[] selected, out _)) return Reading.Errors;
        int[] kept = [.. selected.Intersect(Sound.Items.Select(i => i.Number))];
        return [.. Reading.Errors, .. check(new ChangesetRequest(Json, Sound, kept)).Except(Reading.Errors)];
    }

    static GedDocument Tree(string gedcomPath)
    {
        using var stream = File.OpenRead(gedcomPath);
        return Ged70Parser.Read(stream);
    }
}
