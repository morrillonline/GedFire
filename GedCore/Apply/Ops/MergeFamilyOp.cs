using System.Text.Json;

namespace GedCore.Apply;

/// <summary>
/// Merge: fold a duplicate FAM of one couple into a survivor. Partners, children, citations, notes and media are
/// unioned, and so are facts: one both records state alike keeps the citations of both, and one they state
/// differently is a conflict the composer resolves through "facts". Pointers to the duplicate move to the survivor.
/// </summary>
public sealed class MergeFamilyOp : ChangeOp
{
    public override string Kind => "mergeFamily";

    public required string Survivor { get; init; }
    public required string Duplicate { get; init; }
    public IReadOnlyList<MergeFactResolution> Facts { get; init; } = [];
    public string? SurvivorNote { get; init; }

    internal override IEnumerable<string> CitedSources =>
        Facts.SelectMany(f => f.Citations).Select(c => c.Source);

    internal static MergeFamilyOp Read(JsonElement el) => new()
    {
        Survivor = JsonRead.Req(el, "survivor", "mergeFamily"),
        Duplicate = JsonRead.Req(el, "duplicate", "mergeFamily"),
        Facts = el.TryGetProperty("facts", out var f)
            ? [.. f.EnumerateArray().Select(MergeFactResolution.Read)]
            : [],
        SurvivorNote = JsonRead.Str(el, "survivorNote"),
    };

    static readonly HashSet<string> Partners = ["HUSB", "WIFE"];
    static readonly HashSet<string> Bookkeeping = ["UID", "CHAN", "CREA"];

    string Context => $"{Kind} {Duplicate} into {Survivor}";

    static bool IsFact(string tag) =>
        tag != "CHIL" && !Partners.Contains(tag) && !RecordMerge.IsAttachment(tag) && !Bookkeeping.Contains(tag);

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
        if (duplicate.Tag != "FAM") { errors.Add($"{Context}: duplicate is not a FAM record"); return; }

        RecordMerge.ResolutionSourcesValid(ctx, Context, Facts, errors);
        if (ctx.Existing(Survivor) is not { } survivor) return;
        if (survivor.Tag != "FAM") { errors.Add($"{Context}: survivor is not a FAM record"); return; }

        var resolved = Facts.Select(f => f.Fact).ToHashSet();
        foreach (var tag in duplicate.Children.Select(c => c.Tag).Where(IsFact).Distinct().Where(t => !resolved.Contains(t)))
        {
            var held = survivor.ChildrenByTag(tag).ToList();
            if (held.Count > 0 && duplicate.ChildrenByTag(tag).Any(d => !held.Any(s => RecordMerge.SameFact(s, d))))
                errors.Add($"{Context}: {tag} differs on both records; resolve in \"facts\"");
        }
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        string survivorXref = state.Resolve(Survivor);
        if (!state.Doc.ByXref.TryGetValue(Duplicate, out var duplicate))
        {
            log.Add($"{Context}: no-op (duplicate already gone)");
            return;
        }
        var survivor = state.Doc.ByXref[survivorXref];
        RequireOneCouple(survivor, duplicate);
        var changes = new List<string>();

        foreach (var resolution in Facts.Where(f => duplicate.ChildrenByTag(f.Fact).Any()))
            RecordMerge.ApplyResolution(
                state, survivor, duplicate, resolution with { Citations = state.ResolveCitations(resolution.Citations) }, changes);

        // Read before anything moves, so a fact the duplicate states twice is carried twice.
        var heldTags = survivor.Children.Select(c => c.Tag).ToHashSet();
        foreach (var node in duplicate.Children.Where(c => !Bookkeeping.Contains(c.Tag)).ToList())
            if (Fold(survivor, node, heldTags.Contains(node.Tag)))
                changes.Add($"{node.Tag} carried over from {Duplicate}");

        int redirected = RecordMerge.Redirect(state, Duplicate, survivorXref);
        if (redirected > 0) changes.Add($"{redirected} pointer(s) redirected {Duplicate} -> {survivorXref}");
        state.RemoveRecord(duplicate);
        if (SurvivorNote is not null) Kin.UpsertNote(state, survivor, SurvivorNote);
        state.Merged(survivorXref, Duplicate);
        state.Mutated();
        state.Touch(survivor);

        log.Add($"{Context}: merged ({string.Join("; ", changes)})");
    }

    void RequireOneCouple(GedRecord survivor, GedRecord duplicate)
    {
        foreach (string tag in Partners)
            if (survivor.FirstChild(tag)?.Value is { } held && duplicate.FirstChild(tag)?.Value is { } other && held != other)
                throw new InvalidOperationException(
                    $"{Context}: the records have different {tag} partners ({held} and {other}); " +
                    "if those are one person, merge them with mergePerson in an earlier op");
    }

    // True when the survivor gained something the node held.
    bool Fold(GedRecord survivor, GedRecord node, bool survivorHadTag)
    {
        if (Partners.Contains(node.Tag))
        {
            if (survivor.Children.Any(c => Partners.Contains(c.Tag) && c.Value == node.Value)) return false;
            int at = node.Tag == "WIFE" && survivor.FirstChild("HUSB") is { } husb ? survivor.Children.IndexOf(husb) + 1 : 0;
            NodeBuilder.Attach(survivor, node, at);
            return true;
        }
        if (node.Tag == "CHIL")
        {
            if (survivor.ChildrenByTag("CHIL").Any(c => c.Value == node.Value)) return false;
            int anchor = survivor.Children.FindIndex(c => c.Tag != "CHIL" && !Partners.Contains(c.Tag));
            NodeBuilder.Attach(survivor, node, anchor < 0 ? null : anchor);
            return true;
        }
        if (RecordMerge.IsAttachment(node.Tag)) return RecordMerge.Union(survivor, node);
        if (!survivorHadTag)
        {
            NodeBuilder.InsertFact(survivor, node);
            return true;
        }

        var same = survivor.ChildrenByTag(node.Tag).FirstOrDefault(s => RecordMerge.SameFact(s, node))
            ?? throw new InvalidOperationException($"{Context}: {node.Tag} differs on both records; resolve in \"facts\"");
        return RecordMerge.UnionAttachments(same, node);
    }
}
