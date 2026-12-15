using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GedCore;
using GedCore.Drafting;
using GedCore.Policy;
using GedCore.Validate.Evidence;

namespace GedFire.Mcp;

// ---------------------------------------------------------------------------
// draft_changeset's outFolder: one changeset per person, each written to its
// own file in one call. A finding that is not ready, and a biography no note
// yet cites, are open decisions, not refusals: the rest is drafted, and each
// person owed a biography gets a brief to write it from.
// ---------------------------------------------------------------------------

/// <summary>Where the per-person changesets go: an existing folder, what each file name starts with, and whether a file may be replaced.</summary>
sealed record DraftFolder(string Folder, string Prefix, bool Replace)
{
    /// <summary>The file a person's changeset is written to, named for the person so that a later draft replaces it.</summary>
    public string PathFor(string target) => Path.Combine(Folder, $"{Prefix}{Stem(target)}.changes.json");

    static string Stem(string xref) =>
        string.Concat(xref.Trim('@').Select(c => Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c));

    /// <summary>True with <paramref name="folder"/> null when outFolder was not given; false with an error naming the argument.</summary>
    public static bool TryRead(DraftChangesetArguments arguments, bool replace, out DraftFolder? folder, out string? error)
    {
        folder = null;
        if (!ToolArguments.TryReadOptionalString(arguments.OutFolder, "outFolder", out string? path, out error)) return false;
        if (!ToolArguments.TryReadOptionalString(arguments.OutPrefix, "outPrefix", out string? prefix, out error)) return false;
        prefix = prefix?.Trim();
        if (path is null)
        {
            error = prefix is null ? null : "outPrefix names the files outFolder writes; give outFolder with it.";
            return error is null;
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            error = "outFolder must not be blank.";
            return false;
        }
        string full = Path.GetFullPath(path.Trim());
        if (DraftInputReader.Given(arguments.OutPath)) error = "give outPath, for one changeset file, or outFolder, for one per person, not both.";
        else if (!Directory.Exists(full)) error = $"outFolder {full} does not exist.";
        else if (prefix is { Length: 0 } || prefix?.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) error = $"outPrefix \"{prefix}\" cannot start a file name.";
        if (error is not null) return false;

        folder = new DraftFolder(full, prefix is null ? "" : prefix + ".", replace);
        return true;
    }
}

sealed class PersonChangesetDrafter(DocumentSession session, ChangesetPolicy? policy)
{
    // One person's changeset as drafted, before it is written.
    sealed record Planned(int Number, PersonGroup Group, DraftResult Draft, string Path, byte[]? Bytes)
    {
        public bool Drafted => Bytes is not null;
    }

    /// <summary>The call's result, or the error that kept it from starting.</summary>
    public async Task<(DraftChangesetResult? Result, string? Error)> DraftAsync(
        DraftChangesetArguments arguments, DraftFolder folder, DraftCheckRequest? check, CancellationToken cancellationToken)
    {
        if (DraftInputReader.Given(arguments.Media) || DraftInputReader.Given(arguments.MediaPath))
            return (null, "outFolder writes one changeset per person, and a media object belongs to no one person; draft media with outPath.");

        var snapshot = await session.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (!DraftCandidates.TryRead(arguments, snapshot.Model, policy, out var candidates, out string? error)) return (null, error);
        var notes = DraftInputReader.ReadNotes(arguments, candidates.Citable.Select(f => f.Id), out error);
        if (error is not null) return (null, error);
        if (notes.Errors.Count > 0) return (new DraftChangesetResult(false, null, [], notes.Errors, null), null);

        var lookup = new ModelDraftLookup(snapshot.Model);
        var citable = candidates.Citable.Concat(notes.Cited).DistinctBy(f => f.Id).ToList();
        var owed = OwedBiographies.Of(candidates.Ready, notes.Notes);
        var decisions = candidates.NotReadyDecisions.Concat(candidates.DeadEndDecisions).ToList();
        var planned = Plan(candidates, notes.Notes, citable, owed, lookup, folder, decisions);
        if (check is not null) decisions.AddRange(UnplacedCards(check, planned));

        var errors = Unwritable(planned, folder);
        var evidence = Evidence(citable, candidates.Records);
        var changesets = planned.Select(p => Describe(p, errors.Count == 0, folder, candidates, lookup, check, evidence, cancellationToken)).ToList();
        var briefs = owed.Records.Select(record => owed.Brief(record, lookup, lookup)).OfType<BiographyBrief>().ToList();
        return (new DraftChangesetResult(errors.Count == 0 && changesets.All(c => c.Success), null, decisions, errors, null)
        {
            Changesets = changesets,
            Briefs = briefs,
        }, null);
    }

    List<Planned> Plan(
        DraftCandidates candidates, IReadOnlyList<DraftNote> notes, List<DraftFinding> citable, OwedBiographies owed,
        ModelDraftLookup lookup, DraftFolder folder, List<DraftDecision> decisions)
    {
        var drafter = new ChangesetDrafter(lookup, policy);
        var planned = new List<Planned>();
        foreach (var group in PersonGroups.Of(candidates.Ready, notes))
        {
            var drafted = OwedBiographies.WithoutBiography(group.Findings, group.Notes);
            var owes = owed.Decision(group.Target, lookup);
            if (drafted.Count == 0 && group.Notes.Count == 0)
            {
                // Nothing to write for them until their biography is.
                if (owes is not null) decisions.Add(owes);
                continue;
            }

            var draft = drafter.Draft(drafted, [.. citable.Where(f => drafted.All(d => d.Id != f.Id))], group.Notes);
            draft = draft with
            {
                Errors = FindingFileLoader.NameFiles(draft.Errors, [.. drafted.Select(d => candidates.Of(d.Id)?.Origin.File ?? $"finding {d.Id}")]),
                Decisions = owes is null ? draft.Decisions : [.. draft.Decisions, owes],
            };
            planned.Add(new Planned(planned.Count + 1, group, draft, folder.PathFor(group.Target),
                draft.Success ? ChangesetFileWriter.Serialize(draft.Changeset!) : null));
        }
        return planned;
    }

    // A file is replaced only when asked, and no changeset is written when one of them cannot be.
    List<string> Unwritable(List<Planned> planned, DraftFolder folder)
    {
        var errors = new List<string>();
        foreach (var plan in planned.Where(p => p.Drafted))
        {
            if (GedcomOverwriteGuard.Refusal(plan.Path, "outFolder", session.DocumentPath) is { } refusal) errors.Add(refusal);
            else if (File.Exists(plan.Path) && !folder.Replace) errors.Add($"{plan.Path} already exists; pass overwrite: true to replace it.");
        }
        foreach (var twice in planned.GroupBy(p => p.Path, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            errors.Add($"{twice.Key} would hold the changesets of {string.Join(" and ", twice.Select(p => p.Group.Target))}; their xrefs give one file name.");
        return errors;
    }

    DraftedChangeset Describe(
        Planned plan, bool writable, DraftFolder folder, DraftCandidates candidates, ModelDraftLookup lookup,
        DraftCheckRequest? check, IReadOnlyList<EvidenceFinding> evidence, CancellationToken cancellationToken)
    {
        var errors = plan.Draft.Errors.ToList();
        string? written = null;
        if (plan.Drafted && writable)
        {
            written = ChangesetFileWriter.TryWrite(plan.Path, plan.Bytes!, folder.Replace, out string? writeError);
            if (writeError is not null) errors.Add(writeError);
        }
        var digest = written is not null && check is not null
            ? new ChangesetCheck(session.DocumentPath, policy).Run(Encoding.UTF8.GetString(plan.Bytes!), check.For(plan.Group.Target), evidence, cancellationToken)
            : null;
        return DraftedChangesets.Describe(plan.Number, plan.Group, plan.Draft with { Errors = errors }, plan.Bytes, written, Origins(candidates), digest) with
        {
            Target = plan.Group.Target,
            Name = lookup.PersonName(plan.Group.Target) is { } name ? GedNamePayload.Plain(name) : null,
        };
    }

    static Dictionary<string, FindingOrigin> Origins(DraftCandidates candidates) =>
        candidates.All.Where(c => c.Draft is not null).GroupBy(c => c.Draft!.Id).ToDictionary(g => g.Key, g => g.First().Origin, StringComparer.Ordinal);

    static IEnumerable<DraftDecision> UnplacedCards(DraftCheckRequest check, List<Planned> planned) =>
        check.Unplaced([.. planned.Select(p => p.Group.Target)]).Select(card => new DraftDecision(DraftDecisionKinds.Open,
            $"card {card.Key} is dealt for {card.Xref}, the person of no changeset drafted here, so it was not priced", []));

    static List<EvidenceFinding> Evidence(List<DraftFinding> citable, IReadOnlyDictionary<string, JsonElement> records) =>
        [.. citable.Select(f => new EvidenceFinding(f.Id, f.Extract, records.TryGetValue(f.Id, out var record) ? FindingRecord.Read(record) : null))];
}

/// <summary>Describes a drafted changeset for the result: its file and hash, what it rests on, and what is left for the author.</summary>
static class DraftedChangesets
{
    /// <param name="bytes">The changeset as serialized; null when it could not be compiled.</param>
    /// <param name="path">Where those bytes were written; null when they were not.</param>
    /// <param name="origins">Where each finding given came from, by id.</param>
    public static DraftedChangeset Describe(
        int number, PersonGroup group, DraftResult draft, byte[]? bytes, string? path,
        IReadOnlyDictionary<string, FindingOrigin> origins, ChangesetCheckDigest? check) =>
        new(number, path, bytes is null ? null : ChangesetFileWriter.Sha256Hex(bytes), draft.Success && check is not { Valid: false }, draft.Errors)
        {
            Items = DraftChangesetDigest.ItemDigests(draft.Changeset),
            Difficulty = group.Difficulty,
            Cards = group.Cards,
            Findings = Hashes(draft.Changeset, origins),
            Decisions = draft.Decisions,
            DecisionsSummary = DraftChangesetDigest.Summarize(draft.Decisions),
            Check = check,
        };

    // Each finding of the changeset's findings table whose draft and argument were read here.
    static IReadOnlyList<FindingHash> Hashes(JsonObject? changeset, IReadOnlyDictionary<string, FindingOrigin> origins) =>
        changeset?["findings"] is not JsonArray table
            ? []
            : [.. table.Select(row => (string?)row?["id"]).OfType<string>().Distinct(StringComparer.Ordinal)
                .Where(id => origins.TryGetValue(id, out var origin) && origin.Sha256 is not null)
                .Select(id => new FindingHash(id, origins[id].Sha256!) { File = origins[id].File })];
}
