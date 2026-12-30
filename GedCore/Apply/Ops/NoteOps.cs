using System.Text.Json;

namespace GedCore.Apply;

/// <summary>
/// CreateOrUpdate for the Note noun: a person's cited biographical prose, or research reasoning
/// (never a dated fact assertion). Key: (record, exact full text). A note with the
/// exact requested text → no-op; "note" naming an existing note's full text →
/// that note is rewritten in place; otherwise → create, after the record's last child.
/// "after" names, by exact text, the note this one then stands directly after.
///
/// Optional <c>citations</c> attach SOUR structures beneath the NOTE (GEDCOM 7
/// allows a citation under a NOTE). This is the narrative-biography form: the
/// generator renders a cited INDI-level note as a prose paragraph with the
/// source footnoted, rather than as plain note text. Citations are upserted
/// idempotently, so re-applying leaves the file byte-identical.
///
/// Purpose "biography" says the note is the person's cited biographical prose
/// and records the citations the op added for biography credit
/// (<see cref="BiographyNotes"/>); the purpose lives in the changeset only and
/// writes nothing extra to the file.
/// </summary>
public sealed class CreateOrUpdateNoteOp : ChangeOp
{
    public const string BiographyPurpose = "biography";

    const string RewrittenAction = "updated (text rewritten)";

    public override string Kind => "createOrUpdateNote";

    public required string Record { get; init; }

    /// <summary>The tag of the fact the note is under; null for a note of the record itself.</summary>
    public string? Fact { get; init; }
    public FactMatch? Match { get; init; }

    /// <summary>Change a shared note every structure that points to it shows.</summary>
    public bool AllRecords { get; init; }
    public required string Text { get; init; }
    public string? ExistingNote { get; init; }
    public string? After { get; init; }
    public string? Mime { get; init; }
    public string? Purpose { get; init; }
    public string ReplacedCitations { get; init; } = "keep";
    public bool DeleteUncitedSources { get; init; }
    public IReadOnlyList<Citation> Citations { get; init; } = [];

    bool IsBiography => string.Equals(Purpose?.Trim(), BiographyPurpose, StringComparison.OrdinalIgnoreCase);

    internal override IEnumerable<string> CitedSources => Citations.Select(c => c.Source);

    internal static CreateOrUpdateNoteOp Read(JsonElement el) => new()
    {
        Record = JsonRead.Req(el, "record", "createOrUpdateNote"),
        Fact = JsonRead.Str(el, "fact"),
        Match = FactMatch.Read(el, "match"),
        AllRecords = JsonRead.Bool(el, "allRecords"),
        Text = JsonRead.Req(el, "text", "createOrUpdateNote"),
        ExistingNote = JsonRead.Str(el, "note"),
        After = JsonRead.Str(el, "after"),
        Mime = JsonRead.Str(el, "mime"),
        Purpose = JsonRead.Str(el, "purpose"),
        ReplacedCitations = JsonRead.Str(el, "replacedCitations") ?? "keep",
        DeleteUncitedSources = JsonRead.Bool(el, "deleteUncitedSources"),
        Citations = Citation.ReadAll(el),
    };

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        ProseXrefGuard.Check($"{Kind} on {Record}", "text", Text, errors);
        if (OpChecks.RejectVoid($"{Kind} on {Record}", Record, errors)) return;
        if (!ctx.Known(Record)) { errors.Add($"{Kind} on {Record}: target not in file"); return; }
        if (Mime is not null && !IsSupportedMime(Mime))
            errors.Add($"{Kind} on {Record}: mime must be text/plain or text/html");
        if (ReplacedCitations is not ("keep" or "drop"))
            errors.Add($"{Kind} on {Record}: replacedCitations must be keep or drop");
        if (Purpose is not null && !IsBiography)
            errors.Add($"{Kind} on {Record}: purpose must be \"{BiographyPurpose}\"");
        else if (IsBiography && !ctx.IsPerson(Record))
            errors.Add($"{Kind} on {Record}: a biography note belongs on a person");
        if (Match is not null && Fact is null)
            errors.Add($"{Kind} on {Record}: \"match\" selects a fact; omit it, or name the fact");
        if (Fact is not null)
        {
            OpChecks.RejectNonFact(ctx, $"{Kind} on {Record}", Record, Fact, errors);
            if (IsBiography) errors.Add($"{Kind} on {Record}: a biography note is the person's own, not a fact's");
        }
        // Citations are optional on a note, but any given must name a known source.
        OpChecks.CitationsValid(ctx, $"{Kind} on {Record}", Citations, errors);
        string requestedText = NodeBuilder.NormalizeText(Text);
        ValidateAfter(ctx, requestedText, errors);
        ctx.PlannedNotes.Add((Record, requestedText));

        var target = ctx.Existing(Record);
        if (target is null) return;
        if (Fact is not null && Parents(target).Count == 0)
        {
            errors.Add($"{Kind} on {Record}: no such {Fact} fact (use createOrUpdateVital to assert it)");
            return;
        }
        var held = HeldNote.Under(Parents(target), ctx.Existing).ToList();
        if (Holding(held, ExistingNote) is null && Holding(held, requestedText) is null)
        {
            if (ExistingNote is not null)
                errors.Add($"{Kind} on {Record}: no note matches \"note\" (and none already has the new text){Handles.Choices(target, null)}");
            else if (Fact is not null && Parents(target).Count > 1)
                errors.Add($"{Kind} on {Record}: ambiguous — {Parents(target).Count} {Fact} facts match; refine \"match\"{Handles.Choices(target, Fact)}");
        }
    }

    // The record itself, or its facts of the tag that pass "match".
    IReadOnlyList<GedRecord> Parents(GedRecord target) => Fact is null ? [target] : Resolve.Facts(target, Fact, Match);

    static HeldNote? Holding(IEnumerable<HeldNote> notes, string? text) =>
        text is null ? null : notes.FirstOrDefault(n => n.Content.FullValue() == NodeBuilder.NormalizeText(text));

    // The note to follow is one the record holds, or one an earlier op of this changeset writes.
    void ValidateAfter(ResolutionContext ctx, string requestedText, List<string> errors)
    {
        if (After is null) return;
        string afterText = NodeBuilder.NormalizeText(After);
        if (afterText == requestedText)
            errors.Add($"{Kind} on {Record}: \"after\" names the note itself");
        else if (ctx.Existing(Record)?.ChildrenByTag("NOTE").Any(note => note.FullValue() == afterText) != true
                 && !ctx.PlannedNotes.Contains((Record, afterText)))
            errors.Add($"{Kind} on {Record}: no note matches \"after\", on the record or written by an earlier op");
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        var target = state.Doc.ByXref[state.Resolve(Record)];
        var written = WriteText(state, target);
        var (held, action) = written;
        var note = held.Content;
        var owner = held.IsShared ? note : target;
        int before = state.Mutations;

        if (Mime is not null && NodeBuilder.SetNoteMime(note, NormalizeMime(Mime)))
        {
            Changed(state, owner);
            action ??= "updated (MIME changed)";
        }

        var heldCitations = BiographyNotes.CitationsOf(note).ToHashSet();
        var heldSources = UncitedSources.CitedBy(note);

        string? disposition = action == RewrittenAction
            ? NodeBuilder.DisposeCitations(state, owner, note, ReplacedCitations)
            : RestatedInPlace(note) ? DropUnrestated(state, owner, note) : null;
        var citeChanges = CitationReconciler.Upsert(state, note, state.ResolveCitations(Citations), Kind);
        if (IsBiography)
        {
            state.AddBiographyCitations(target.Xref!, BiographyNotes.CitationsOf(note).Where(c => !heldCitations.Contains(c)));
            state.AddBiographyText(target.Xref!, note.FullValue());
        }
        if (held.IsShared && (action is not null || state.Mutations > before)) RequireAllRecords(state, note);
        string? placement = Place(state, target, held.Link);

        var parts = new[] { action, placement, disposition }.OfType<string>().Concat(citeChanges).ToList();
        log.Add($"{Kind} on {target.Xref}: {(parts.Count == 0 ? "no-op (already present)" : string.Join("; ", parts))}");
        if (DeleteUncitedSources) state.SourcesToDeleteIfUncited.AddRange(heldSources);
    }

    // A note "rewritten" to its own text: the text stands, but the citations are still replaced.
    bool RestatedInPlace(GedRecord note) =>
        ExistingNote is not null && ReplacedCitations == "drop"
        && NodeBuilder.NormalizeText(ExistingNote) == note.FullValue() && NodeBuilder.NormalizeText(Text) == note.FullValue();

    // Only the citations the op does not restate go, so applying the same op again changes nothing.
    string? DropUnrestated(ApplyState state, GedRecord target, GedRecord note)
    {
        var restated = state.ResolveCitations(Citations).Select(c => (c.Source, c.Page)).ToHashSet();
        var dropped = note.ChildrenByTag("SOUR").Where(s => !restated.Contains((s.Value, s.FirstChild("PAGE")?.Value))).ToList();
        if (dropped.Count == 0) return null;
        foreach (var citation in dropped) note.Children.Remove(citation);
        Changed(state, target);
        return "replacedCitations=drop: dropped " +
            string.Join(", ", dropped.Select(c => c.FirstChild("PAGE")?.Value is { Length: > 0 } page ? $"{c.Value} ({page})" : c.Value));
    }

    // The note to follow is found as the record now stands, so it may be one an earlier op wrote.
    string? Place(ApplyState state, GedRecord target, GedRecord note)
    {
        if (After is null) return null;
        string afterText = NodeBuilder.NormalizeText(After);
        var parent = note.Parent!;
        var anchor = HeldNote.Under([parent], xref => state.Doc.ByXref.GetValueOrDefault(xref))
            .FirstOrDefault(n => !ReferenceEquals(n.Link, note) && n.Content.FullValue() == afterText)?.Link
            ?? throw new InvalidOperationException($"{Kind} on {target.Xref}: no note matches \"after\"");
        int at = parent.Children.IndexOf(anchor) + 1;
        if (at < parent.Children.Count && ReferenceEquals(parent.Children[at], note)) return null;

        parent.Children.Remove(note);
        NodeBuilder.Attach(parent, note, parent.Children.IndexOf(anchor) + 1);
        Changed(state, target);
        return "placed after the note named by \"after\"";
    }

    // The note with the requested text, else the named note rewritten, else a new note; the action is null when the text was already present.
    (HeldNote Note, string? Action) WriteText(ApplyState state, GedRecord target)
    {
        string requestedText = NodeBuilder.NormalizeText(Text);
        var parents = Parents(target);
        var held = HeldNote.Under(parents, xref => state.Doc.ByXref.GetValueOrDefault(xref)).ToList();
        if (Holding(held, requestedText) is { } identical) return (identical, null);

        if (Holding(held, ExistingNote) is { } matched)
        {
            NodeBuilder.SetNoteText(matched.Content, requestedText);
            Changed(state, matched.IsShared ? matched.Content : target);
            return (matched, RewrittenAction);
        }

        if (parents.Count != 1)
            throw new InvalidOperationException($"{Kind} on {target.Xref}: {parents.Count} {Fact} facts match; the note needs one");
        var created = NodeBuilder.NoteNode(parents[0].Level + 1, requestedText, Mime is null ? null : NormalizeMime(Mime));
        NodeBuilder.Attach(parents[0], created);
        Changed(state, target);
        return (new HeldNote(created, created), "created");
    }

    void RequireAllRecords(ApplyState state, GedRecord shared)
    {
        int pointers = SharedNotes.PointerCount(state.Doc, shared.Xref!);
        if (pointers > 1 && !AllRecords)
            throw new InvalidOperationException(
                $"{Kind} on {Record}: shared note {shared.Xref} is held in {pointers} places; set \"allRecords\": true to change it for all of them");
    }

    static void Changed(ApplyState state, GedRecord target)
    {
        state.Mutated();
        state.Touch(target);
    }

    static string? NormalizeMime(string mime) => mime.Trim().ToLowerInvariant() switch
    {
        "text/plain" => null,
        "text/html" => "text/html",
        _ => null,
    };

    static bool IsSupportedMime(string mime) =>
        mime.Trim().Equals("text/plain", StringComparison.OrdinalIgnoreCase)
        || mime.Trim().Equals("text/html", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Delete for the Note noun, keyed by the note's exact full text. Absent → no-op. Its citations go with it;
/// with "deleteUncitedSources" so does each source they named that nothing in the file cites once every op has applied.
/// With "fact" the note is one under a fact of that tag, such as a note on the NAME. A note the record holds as a
/// pointer to a shared note loses the pointer; the shared note is deleted once nothing in the file points to it.
/// </summary>
public sealed class DeleteNoteOp : ChangeOp
{
    public override string Kind => "deleteNote";

    public required string Record { get; init; }
    public required string Note { get; init; }
    public bool DeleteUncitedSources { get; init; }

    /// <summary>The tag of the fact that holds the note; null for a note of the record itself.</summary>
    public string? Fact { get; init; }

    internal static DeleteNoteOp Read(JsonElement el) => new()
    {
        Record = JsonRead.Req(el, "record", "deleteNote"),
        Note = JsonRead.Req(el, "note", "deleteNote"),
        DeleteUncitedSources = JsonRead.Bool(el, "deleteUncitedSources"),
        Fact = JsonRead.Str(el, "fact"),
    };

    string Context(string record) => Fact is null ? $"{Kind} on {record}" : $"{Kind} {Fact} on {record}";

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        if (!ctx.Known(Record)) { errors.Add($"{Context(Record)}: target not in file"); return; }
        if (Fact is not null && ctx.Existing(Record) is { } target && Held(ctx.Existing, target).Count is > 1 and var count)
            errors.Add(Ambiguous(Record, count));
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        // Validate accepts a Record that ctx.Known() resolves through the
        // placeholder plan (a record an earlier op in this changeset
        // created), so Apply must resolve it before using it as a doc key.
        var record = state.Resolve(Record);
        var target = state.Doc.ByXref[record];
        string context = Context(record);
        var held = Held(xref => state.Doc.ByXref.GetValueOrDefault(xref), target);
        if (Fact is not null && held.Count > 1) throw new InvalidOperationException(Ambiguous(record, held.Count));
        if (held.Count == 0)
        {
            log.Add($"{context}: no-op (absent)");
            return;
        }

        var note = held[0];
        var cited = note.IsPointerValue ? null : UncitedSources.CitedBy(note);
        note.Parent!.Children.Remove(note);
        state.Mutated();
        state.Touch(target);
        if (cited is null)
        {
            state.SharedNotesToDeleteIfUnused.Add((note.Value, DeleteUncitedSources));
            log.Add($"{context}: pointer to shared note {note.Value} removed");
            return;
        }
        log.Add($"{context}: deleted");
        if (DeleteUncitedSources) state.SourcesToDeleteIfUncited.AddRange(cited);
    }

    // The notes with the text: the record's own, or those under its facts of the tag. A note written in place comes
    // before a pointer to a shared note with the same text.
    List<GedRecord> Held(Func<string, GedRecord?> recordOf, GedRecord target)
    {
        string text = NodeBuilder.NormalizeText(Note);
        IEnumerable<GedRecord> parents = Fact is null ? [target] : target.ChildrenByTag(Fact);
        return [.. HeldNote.Under(parents, recordOf).Where(n => n.Content.FullValue() == text).Select(n => n.Link)];
    }

    string Ambiguous(string record, int count) => $"{Context(record)}: {count} notes under the record's {Fact} facts have that text; the op removes exactly one";
}

/// <summary>
/// Shared notes (level-0 SNOTE records, NOTE in GEDCOM 5.5) and the pointers to them. A shared note whose pointer an op
/// removed is deleted once nothing points to it; <see cref="DeleteUnused"/> runs after every op of the run has applied.
/// </summary>
internal static class SharedNotes
{
    /// <summary>The text of the shared note <paramref name="pointer"/> points to, or null when it is not such a pointer.</summary>
    public static string? TextOf(Func<string, GedRecord?> recordOf, GedRecord pointer) =>
        pointer.IsPointerValue && !pointer.IsVoidPointer && recordOf(pointer.Value) is { Tag: "SNOTE" or "NOTE" } shared
            ? shared.FullValue()
            : null;

    public static void DeleteUnused(ApplyState state, List<string> log)
    {
        foreach (var byNote in state.SharedNotesToDeleteIfUnused.GroupBy(n => n.Xref, StringComparer.Ordinal))
        {
            if (state.Doc.ByXref.GetValueOrDefault(byNote.Key) is not { Tag: "SNOTE" or "NOTE" } shared) continue;
            if (PointerCount(state.Doc, byNote.Key) > 0) continue;
            if (byNote.Any(n => n.DeleteUncitedSources)) state.SourcesToDeleteIfUncited.AddRange(UncitedSources.CitedBy(shared));
            state.RemoveRecord(shared);
            log.Add($"deleteNote: shared note {byNote.Key} deleted, now pointed to nowhere");
        }
    }

    public static int PointerCount(GedDocument doc, string xref) => doc.Records.Sum(r => Pointers(r, xref));

    static int Pointers(GedRecord node, string xref) =>
        node.Children.Sum(c => (c.Tag is "NOTE" or "SNOTE" && c.Value == xref ? 1 : 0) + Pointers(c, xref));
}

/// <summary>
/// Deletes the sources a note's removed citations named, once nothing left in the file cites them. Ops only nominate
/// them; <see cref="Delete"/> runs after every op of the run has applied, so a source a later op cites again stays.
/// </summary>
internal static class UncitedSources
{
    public static IReadOnlyList<string> CitedBy(GedRecord note) =>
        [.. note.ChildrenByTag("SOUR").Select(c => c.Value).Where(x => x != GedRecord.VoidPointer).Distinct(StringComparer.Ordinal)];

    public static void Delete(ApplyState state, List<string> log)
    {
        foreach (string xref in state.SourcesToDeleteIfUncited.Distinct(StringComparer.Ordinal))
        {
            if (state.Doc.ByXref.GetValueOrDefault(xref) is not { Tag: "SOUR" } source) continue;
            if (SourceCitations.Count(state.Doc.Records, xref) > 0) continue;
            state.RemoveRecord(source);
            log.Add($"deleteUncitedSources: source {xref} deleted, now cited nowhere");
        }
    }
}
