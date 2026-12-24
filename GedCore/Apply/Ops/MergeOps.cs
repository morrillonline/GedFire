using System.Text.Json;

namespace GedCore.Apply;

/// <summary>
/// One tag's disposition when both the survivor and the duplicate carry it
/// with a different value: keep the survivor's, keep the duplicate's, or
/// replace both with an explicit merged value. Citations attach to whichever
/// instance survives — the mechanism for citing a fact that was previously
/// uncited on both sides, now supported by the evidence that identified the
/// duplicate.
/// </summary>
public sealed record MergeFactResolution(string Fact, string Keep, EventValue? Value,
                                    IReadOnlyList<Citation> Citations,
                                    IReadOnlyList<SubStructure>? Substructures = null)
{
    internal static MergeFactResolution Read(JsonElement el) => new(
        JsonRead.Req(el, "fact", "merge facts"),
        JsonRead.Str(el, "keep") ?? "value",
        EventValue.ReadFact(el),
        Citation.ReadAll(el),
        SubStructure.ReadList(el, "substructures"));
}

/// <summary>
/// Merge: fold a duplicate INDI into a survivor. Facts present on only one
/// side are unioned onto the survivor automatically, citations intact. A
/// fact tag present on BOTH sides with a different value/date/place is a
/// conflict the composer must resolve explicitly via "facts" — the tool
/// never guesses which record's claim is better evidence; that judgment
/// belongs to whoever reviewed the records closely enough to identify the
/// duplicate in the first place.
///
/// Every FAMS/FAMC the duplicate held is relocated onto the survivor (a role
/// the survivor already holds in the same family is dropped, not
/// duplicated); every remaining pointer to the duplicate elsewhere in the
/// file (FAM HUSB/WIFE/CHIL back-references) is redirected to the survivor.
/// The duplicate record is then deleted. A NOTE is left on the survivor only
/// when "survivorNote" gives its text.
/// </summary>
public sealed class MergePersonOp : ChangeOp
{
    public override string Kind => "mergePerson";

    public required string Survivor { get; init; }
    public required string Duplicate { get; init; }
    public IReadOnlyList<MergeFactResolution> Facts { get; init; } = [];
    public string? SurvivorNote { get; init; }

    internal override IEnumerable<string> CitedSources =>
        Facts.SelectMany(f => f.Citations).Select(c => c.Source);

    internal static MergePersonOp Read(JsonElement el) => new()
    {
        Survivor = JsonRead.Req(el, "survivor", "mergePerson"),
        Duplicate = JsonRead.Req(el, "duplicate", "mergePerson"),
        Facts = el.TryGetProperty("facts", out var f)
            ? [.. f.EnumerateArray().Select(MergeFactResolution.Read)]
            : [],
        SurvivorNote = JsonRead.Str(el, "survivorNote"),
    };

    private string Context => $"{Kind} {Duplicate} into {Survivor}";
    private static readonly HashSet<string> RelationshipTags = ["FAMC", "FAMS"];
    private static readonly HashSet<string> Bookkeeping = ["UID", "CHAN", "CREA"];
    private static readonly HashSet<string> Unmerged = [.. RelationshipTags, .. Bookkeeping];

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        ProseXrefGuard.Check(Context, "survivorNote", SurvivorNote, errors);
        if (Survivor == Duplicate)
        { errors.Add($"{Context}: survivor and duplicate are the same xref"); return; }
        if (OpChecks.RejectVoid(Context, Survivor, errors)) return;
        if (OpChecks.RejectVoid(Context, Duplicate, errors)) return;
        if (!ctx.Known(Survivor)) { errors.Add($"{Context}: survivor not in file"); return; }

        var duplicate = ctx.Existing(Duplicate);
        if (duplicate is null) return;   // already merged away, or never existed — apply-time no-op
        if (duplicate.Tag != "INDI") { errors.Add($"{Context}: duplicate is not an INDI record"); return; }

        var survivor = ctx.Existing(Survivor);
        if (survivor is null) return;   // created earlier this run — nothing to inspect yet
        if (survivor.Tag != "INDI") { errors.Add($"{Context}: survivor is not an INDI record"); return; }

        var resolved = new HashSet<string>(Facts.Select(f => f.Fact));
        foreach (var tag in duplicate.Children.Select(c => c.Tag).Distinct())
        {
            if (Unmerged.Contains(tag)) continue;
            var onSurvivor = survivor.ChildrenByTag(tag).ToList();
            if (onSurvivor.Count == 0) continue;   // pure union, no conflict
            bool differs = duplicate.ChildrenByTag(tag)
                .Any(d => !onSurvivor.Any(s => RecordMerge.SameFact(s, d)));
            if (differs && !resolved.Contains(tag))
                errors.Add($"{Context}: {tag} differs on both records; resolve in \"facts\"");
        }

        RecordMerge.ResolutionSourcesValid(ctx, Context, Facts, errors);
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        // Survivor could in principle name a record ctx.Known() accepted via
        // the placeholder plan; resolve defensively even though a genuine
        // merge target is always pre-existing in practice.
        string survivorXref = state.Resolve(Survivor);
        if (!state.Doc.ByXref.TryGetValue(Duplicate, out var duplicate))
        {
            log.Add($"{Context}: no-op (duplicate already gone)");
            return;
        }
        var survivor = state.Doc.ByXref[survivorXref];
        // A fact resolution's citation may name a source another op in this
        // same changeset just created via placeholder.
        var resolved = Facts
            .Select(f => f with { Citations = state.ResolveCitations(f.Citations) })
            .ToDictionary(f => f.Fact);
        var changes = new List<string>();

        foreach (var tag in duplicate.Children.Select(c => c.Tag).Distinct().ToList())
        {
            if (Unmerged.Contains(tag)) continue;
            if (resolved.TryGetValue(tag, out var resolution))
                RecordMerge.ApplyResolution(state, survivor, duplicate, resolution, changes);
            else if (!survivor.ChildrenByTag(tag).Any())
                foreach (var node in duplicate.ChildrenByTag(tag).ToList())
                {
                    duplicate.Children.Remove(node);
                    NodeBuilder.InsertFact(survivor, NodeBuilder.Relevel(node, survivor.Level + 1));
                    changes.Add($"{tag} carried over from {Duplicate}");
                    state.Mutated();
                    state.Touch(survivor);
                }
            else if (KeepEvidence(survivor, duplicate, tag))
            {
                changes.Add($"{tag} citations carried over from {Duplicate}");
                state.Mutated();
            }
        }

        foreach (var relTag in new[] { "FAMS", "FAMC" })
            foreach (var node in duplicate.ChildrenByTag(relTag).ToList())
            {
                duplicate.Children.Remove(node);
                if (survivor.ChildrenByTag(relTag).Any(s => s.Value == node.Value))
                {
                    changes.Add($"{relTag} {node.Value} already on survivor; duplicate's link dropped");
                    continue;
                }
                int anchor = relTag == "FAMS"
                    ? survivor.Children.FindIndex(c => c.Tag is "FAMC" or "NOTE" or "SNOTE" or "UID")
                    : survivor.Children.FindIndex(c => c.Tag is "NOTE" or "SNOTE" or "UID");
                NodeBuilder.Attach(survivor, NodeBuilder.Relevel(node, 1), at: anchor < 0 ? null : anchor);
                changes.Add($"{relTag} {node.Value} carried over from {Duplicate}");
                state.Mutated();
                state.Touch(survivor);
            }

        int redirected = RecordMerge.Redirect(state, Duplicate, survivorXref);
        if (redirected > 0) changes.Add($"{redirected} pointer(s) redirected {Duplicate} -> {survivorXref}");

        state.RemoveRecord(duplicate);
        if (SurvivorNote is not null) Kin.UpsertNote(state, survivor, SurvivorNote);
        state.Merged(survivorXref, Duplicate);
        state.Touch(survivor);

        log.Add($"{Context}: merged ({string.Join("; ", changes)})");
    }

    // Validate has refused differing statements, so each of the duplicate's has a match on the survivor.
    static bool KeepEvidence(GedRecord survivor, GedRecord duplicate, string tag)
    {
        bool gained = false;
        foreach (var node in duplicate.ChildrenByTag(tag).ToList())
            if (tag is "SOUR" or "SNOTE" or "OBJE")
                gained |= RecordMerge.Union(survivor, node);
            else if (survivor.ChildrenByTag(tag).FirstOrDefault(s => RecordMerge.SameFact(s, node)) is { } same)
                gained |= RecordMerge.UnionAttachments(same, node);
        return gained;
    }
}
