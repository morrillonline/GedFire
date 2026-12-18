using System.Text.Json;
using GedCore.Drafting;
using GedCore.Policy;
using GedFire.Gen;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// The findings offered to a per-person draft. Unlike a draft to one file,
// which refuses the whole set when one finding cannot be drafted, a finding
// that validate_finding finds not ready is set aside and named, and the rest
// are drafted.
// ---------------------------------------------------------------------------

/// <summary>One finding offered: its draft when it could be read, where it came from, and whether validate_finding finds it ready.</summary>
sealed record DraftCandidate(string Label, DraftFinding? Draft, FindingValidation Validation, FindingOrigin Origin)
{
    /// <summary>A finding ruled about nobody in the tree is left out, as a draft to one file leaves it out.</summary>
    public bool Unmatched { get; init; }

    /// <summary>A valid search that found nothing drafts nothing, and is reported as a dead-end decision.</summary>
    public bool DeadEnd => Validation.Valid && Draft?.IsDeadEnd == true;

    public bool Ready => !Unmatched && Draft is not null && Validation.ReadyToDraft;

    /// <summary>The open decision that sets the finding aside; the stage that owns the fault settles it.</summary>
    public DraftDecision NotReady() => new(DraftDecisionKinds.Open,
        $"not ready: {Validation.Id ?? Label} is left out of the draft: {Why}", Validation.Id is { } id ? [id] : []);

    string Why =>
        Validation.Errors.Count > 0 ? string.Join("; ", Validation.Errors)
        : Validation.DraftGaps.Count > 0 ? $"draftGaps: {string.Join("; ", Validation.DraftGaps)}"
        : "it has no draft";
}

/// <param name="Citable">Every finding a fact or note may cite: each one offered that has a draft, ready or not, and those staged beside them.</param>
/// <param name="Records">The record of each finding that holds one, by id, for the evidence checks.</param>
sealed record DraftCandidates(
    IReadOnlyList<DraftCandidate> All, IReadOnlyList<DraftFinding> Citable, IReadOnlyDictionary<string, JsonElement> Records)
{
    public static readonly DraftCandidates None = new([], [], new Dictionary<string, JsonElement>());

    public IReadOnlyList<DraftFinding> Ready => [.. All.Where(c => c.Ready).Select(c => c.Draft!)];

    public IEnumerable<DraftDecision> NotReadyDecisions => All.Where(c => !c.Ready && !c.Unmatched && !c.DeadEnd).Select(c => c.NotReady());

    public IEnumerable<DraftDecision> DeadEndDecisions => All.Where(c => c.DeadEnd).Select(c => DraftDecision.DeadEnd(c.Draft!));

    /// <summary>Where the finding came from, by its id.</summary>
    public DraftCandidate? Of(string id) => All.FirstOrDefault(c => c.Draft?.Id == id);

    /// <summary>False with the error when the findings were given in more than one form, in a form that cannot be read, or outside <paramref name="paths"/>.</summary>
    public static bool TryRead(
        DraftChangesetArguments arguments, GedModel model, ChangesetPolicy? policy, ToolPaths paths, out DraftCandidates candidates, out string? error)
    {
        candidates = None;
        var validator = new FindingValidator(model, policy, requireDraft: false);
        if (DraftInputReader.Given(arguments.FindingPaths))
        {
            if (DraftInputReader.Given(arguments.Findings) || DraftInputReader.Given(arguments.InputPath))
            {
                error = "give findingPaths, or findings or inputPath, not both.";
                return false;
            }
            if (!DraftInputReader.TryReadFiles(arguments.FindingPaths, paths, out var files, out error)) return false;
            candidates = FromFiles(files, validator, paths);
            return true;
        }

        if (!DraftInputReader.TryReadEntries(arguments, paths, out var entries, out error)) return false;
        if (DraftInputReader.LeftOut(arguments, entries)) return true;
        if (entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() == 0)
        {
            error = "findings must be a non-empty array of finding objects.";
            return false;
        }
        candidates = FromEntries(entries, validator);
        return true;
    }

    static DraftCandidates FromFiles(IReadOnlyList<(FindingFile File, FindingOrigin Origin)> files, FindingValidator validator, ToolPaths paths)
    {
        var batch = FindingBatch.Of([.. files.Select(f => f.File)], paths);
        return new DraftCandidates(
            [.. files.Select(f => new DraftCandidate(f.File.Name, f.File.Draft, validator.Validate(f.File, batch.Citable), f.Origin)
            {
                Unmatched = f.File.IsValid && f.File.IsUnmatched,
            })],
            batch.Citable, batch.Records);
    }

    static DraftCandidates FromEntries(JsonElement entries, FindingValidator validator)
    {
        var validations = validator.ValidateEntries(entries);
        var all = entries.EnumerateArray().Select((entry, index) => new DraftCandidate(
            $"findings[{index}]", ReadEntry(entry), validations[index], new FindingOrigin(null, FindingDraftHash.OfEntry(entry)))).ToList();
        return new DraftCandidates(all, [.. all.Select(c => c.Draft).OfType<DraftFinding>()], new Dictionary<string, JsonElement>());
    }

    static DraftFinding? ReadEntry(JsonElement entry)
    {
        using var single = JsonDocument.Parse("[" + entry.GetRawText() + "]");
        var (read, errors) = DraftFindingReader.Read(single.RootElement);
        return errors.Count == 0 ? read[0] : null;
    }
}
