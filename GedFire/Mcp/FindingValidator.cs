using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using GedCore.Drafting;
using GedCore.Policy;
using GedFire.Gen;
using GedFire.Schemas;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// Checks one finding the way draft_changeset would take it. The shape checks
// are always made; with a document, a finding that is ready is also compiled
// on its own by the same drafter draft_changeset uses, so validate_finding's
// errors are draft_changeset's errors, word for word, and a finding is ready
// to draft exactly when draft_changeset would compile it.
// ---------------------------------------------------------------------------

/// <summary>One xref a finding names: <see cref="Exists"/> (with the record's name) for a document record, <see cref="Declared"/> for a placeholder.</summary>
public sealed record FindingBinding(string Ref, string At)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Exists { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Declared { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Name { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Lifespan { get; init; }
}

public sealed record FindingValidation(
    string? File, string? Id, bool Valid, IReadOnlyList<string> Errors, bool ReadyToDraft,
    IReadOnlyList<string> DraftGaps, IReadOnlyList<FindingBinding> Bindings, string SchemaVersion)
{
    /// <summary>The evidence diagnostics on a finding ready to draft against a document; they never make it invalid.</summary>
    public IReadOnlyList<FindingWarning> Warnings { get; init; } = [];

    /// <summary>The file validate_finding's write created; null when it wrote none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Path { get; init; }
}

/// <summary>
/// Validates findings against <paramref name="model"/> when given, or without a document when null. With
/// <paramref name="evidence"/>, a finding ready to draft is also given the evidence checks it alone decides.
/// </summary>
public sealed class FindingValidator(GedModel? model, ChangesetPolicy? policy, bool requireDraft, FindingEvidence? evidence = null)
{
    readonly FindingBinder _binder = new(model);

    /// <inheritdoc cref="Validate(FindingFile, IReadOnlyList{DraftFinding})"/>
    public FindingValidation Validate(FindingFile file) => Validate(file, []);

    /// <summary>
    /// A finding file, read by <see cref="FindingFileReader"/>. Its draft is checked even while draftGaps keep it from drafting;
    /// what only a complete finding needs (every new person linked, something to compile) then shows as not ready, not as an error.
    /// </summary>
    /// <param name="others">The findings a fact or relation of this one may cite: the rest of the batch, and the files beside a single file.</param>
    public FindingValidation Validate(FindingFile file, IReadOnlyList<DraftFinding> others)
    {
        var errors = file.Errors.ToList();
        if (requireDraft && file.NotReadyReason is { } reason) errors.Insert(0, reason);
        if (requireDraft && file.ConsumedReason is { } consumed) errors.Insert(0, consumed);
        bool compiles = errors.Count == 0 && file.NotReadyReason is null && !file.IsConsumed;
        Compiled? compiled = null;
        if (file.Draft is { } draft)
        {
            compiled = Compile(new CitedFindings(draft, others), compiles, complete: file.Gaps.Count == 0);
            errors.AddRange(CitedFindings.Relabel(compiled.Errors, $"{file.Name} (findings[0])"));
        }
        errors.AddRange(LocatorFaults(compiled?.Finding.Finding.Source, $"{file.Name} (findings[0])"));
        var recordBindings = _binder.Record(file.Record);
        errors.AddRange(recordBindings.Where(b => b.Exists == false).Select(b => $"{file.Name}: {b.At} {b.Ref} is not a person in the document."));

        bool ready = compiles && errors.Count == 0 && !file.IsDeadEnd;
        return new FindingValidation(
            file.Name, file.Id, errors.Count == 0, errors, ready, file.Gaps,
            [.. _binder.Draft(file.Draft, "draft."), .. recordBindings], SchemaCatalog.FindingFile.Version)
        {
            Warnings = ready ? Warnings(compiled) : [],
        };
    }

    /// <summary>Every entry of a findings array, as draft_changeset's findings or inputPath take it; a fact or relation may cite another entry.</summary>
    public IReadOnlyList<FindingValidation> ValidateEntries(JsonElement entries)
    {
        var list = entries.EnumerateArray().ToList();
        var drafts = list.Select(ReadEntry).Select(r => r.Finding).OfType<DraftFinding>().ToList();
        return [.. list.Select((entry, index) => Validate(entry, index, drafts))];
    }

    /// <summary>The <paramref name="index"/>-th entry of a findings array, as draft_changeset's findings or inputPath take it.</summary>
    public FindingValidation Validate(JsonElement entry, int index) => Validate(entry, index, []);

    FindingValidation Validate(JsonElement entry, int index, IReadOnlyList<DraftFinding> others)
    {
        string path = $"findings[{index}]";
        var (draft, readErrors) = ReadEntry(entry);
        var errors = readErrors.Select(e => e.Replace("findings[0]", path)).ToList();
        Compiled? compiled = null;
        if (draft is not null)
        {
            compiled = Compile(new CitedFindings(draft, others), compiles: true, complete: true);
            errors.AddRange(CitedFindings.Relabel(compiled.Errors, path));
            errors.AddRange(LocatorFaults(draft.Source, path));
        }

        string? id = entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("id", out var given)
                     && given.ValueKind == JsonValueKind.String ? given.GetString() : null;
        bool ready = errors.Count == 0 && draft?.IsDeadEnd != true;
        return new FindingValidation(
            null, id, errors.Count == 0, errors, ready, [], _binder.Draft(draft, path + "."), SchemaCatalog.Finding.Version)
        {
            Warnings = ready ? Warnings(compiled) : [],
        };
    }

    static IEnumerable<string> LocatorFaults(DraftSource? source, string path) =>
        source?.Locator is { } locator && GedCore.RepeatedSourceInPage.Fault(locator, source.Name, source.Author) is { } fault
            ? [$"{path}.source.locator {fault}."]
            : [];

    static (DraftFinding? Finding, IReadOnlyList<string> Errors) ReadEntry(JsonElement entry)
    {
        using var single = JsonDocument.Parse("[" + entry.GetRawText() + "]");
        var (read, errors) = DraftFindingReader.Read(single.RootElement);
        return (errors.Count == 0 ? read[0] : null, errors);
    }

    // The finding checked, its drafter errors, and the changeset compiled from it when it compiled without one.
    sealed record Compiled(CitedFindings Finding, IReadOnlyList<string> Errors, JsonObject? Changeset);

    // Without a document, the rules the finding alone decides; with one, the drafter's own refusals, compiling when the finding
    // could be drafted and asserts something. Only the checked finding is drafted; the findings it cites lend their records.
    // Its biography's notes are not given, so a biography finding is not yet refused for lacking a citing note.
    Compiled Compile(CitedFindings finding, bool compiles, bool complete)
    {
        IReadOnlyList<DraftFinding> drafted = [finding.Finding];
        if (model is null) return new(finding, ChangesetDrafter.CheckWithoutDocument(drafted, complete, finding.Cited), null);
        var drafter = new ChangesetDrafter(new ModelDraftLookup(model), policy);
        if (!compiles || !finding.Finding.HasClaims) return new(finding, drafter.Check(drafted, complete, finding.Cited), null);
        var draft = drafter.Draft(drafted, finding.Cited);
        return new(finding, draft.Errors, draft.Success ? draft.Changeset : null);
    }

    IReadOnlyList<FindingWarning> Warnings(Compiled? compiled) =>
        evidence is not null && compiled is { Changeset: { } changeset } ? evidence.Check(changeset, compiled.Finding) : [];
}