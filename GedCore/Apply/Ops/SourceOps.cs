using System.Text.Json;
namespace GedCore.Apply;

/// <summary>
/// CreateOrUpdate for the Source noun. Key: xref. Absent → create a SOUR
/// record (AUTH, TITL, PUBL, ABBR and a composed provenance NOTE). Present → compare the
/// provided fields and update only those that differ; fields the request
/// omits are left alone.
/// </summary>
public sealed class CreateOrUpdateSourceOp : ChangeOp
{
    public override string Kind => "createOrUpdateSource";

    public required string Xref { get; init; }
    public string? Auth { get; init; }
    public string? Title { get; init; }
    public string? Publ { get; init; }
    public string? Abbr { get; init; }
    public string? Url { get; init; }
    /// <summary>The whole NOTE, in place of the composed one; "" removes it.</summary>
    public string? Note { get; init; }
    /// <summary>Update a shared record in place, for every citation of it.</summary>
    public bool AllCitations { get; init; }

    internal static CreateOrUpdateSourceOp Read(JsonElement el) => new()
    {
        Xref = JsonRead.Req(el, "xref", "createOrUpdateSource"),
        Auth = JsonRead.Str(el, "auth"),
        Title = JsonRead.Str(el, "title"),
        Publ = JsonRead.Str(el, "publ"),
        Abbr = JsonRead.Str(el, "abbr"),
        Url = JsonRead.Str(el, "url"),
        Note = JsonRead.Str(el, "note"),
        AllCitations = JsonRead.Bool(el, "allCitations"),
    };

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        ProseXrefGuard.Check($"{Kind} {Xref}", "title", Title, errors);
        ProseXrefGuard.Check($"{Kind} {Xref}", "auth", Auth, errors);
        ProseXrefGuard.Check($"{Kind} {Xref}", "publ", Publ, errors);
        ProseXrefGuard.Check($"{Kind} {Xref}", "abbr", Abbr, errors);
        ProseXrefGuard.Check($"{Kind} {Xref}", "note", Note, errors);
        if (Note is not null && Url is not null)
            errors.Add($"{Kind} {Xref}: note replaces the composed NOTE that url is kept in; give one of them");
        if (OpChecks.RejectVoid(Kind, Xref, errors)) return;
        // Where one citation was read changes only on a copy, for the fact that needs it.
        if (AllCitations && Url is not null)
            errors.Add($"{Kind} {Xref}: allCitations sets only auth, title, publ, abbr and note; put url in an op without it");
        if (Placeholder.RejectRealRecordCollision(ctx, Xref) is string collision)
        { errors.Add($"{Kind} {Xref}: {collision}"); return; }
        var existing = ctx.Existing(Xref);
        if (existing is null)
        {
            if (!ctx.Planned.Contains(Xref))
            {
                if (Title is null)
                    errors.Add($"{Kind} {Xref}: title required to create a source");
                if (!Placeholder.IsPlaceholder(Xref))
                    errors.Add($"{Kind} {Xref}: not a placeholder — creating a new source requires an " +
                               "@New<token>@ xref (apply mints the real identity), not a caller-chosen one");
                else
                {
                    var registerError = ctx.Placeholders.Register(Xref, PlaceholderKind.Source);
                    if (registerError is not null) errors.Add($"{Kind} {Xref}: {registerError}");
                }
            }
            else if (Placeholder.IsPlaceholder(Xref) &&
                     (!ctx.Placeholders.TryGetKind(Xref, out var kind) || kind != PlaceholderKind.Source))
            {
                errors.Add($"{Kind} {Xref}: registered as a different kind of placeholder");
            }
            ctx.Planned.Add(Xref);
        }
        else if (existing.Tag != "SOUR")
            errors.Add($"{Kind} {Xref}: not a SOUR record");
    }

    internal bool UpdatesAnything => Auth is not null || Title is not null || Publ is not null || Abbr is not null || Url is not null || Note is not null;

    internal override void Apply(ApplyState state, List<string> log)
    {
        string xref = state.Resolve(Xref);
        var existing = state.Doc.ByXref.GetValueOrDefault(xref);
        if (existing is not null && !AllCitations && state.ItemSourceRedirects.TryGetValue(xref, out var stand))
        {
            log.Add($"{Kind} {xref}: shared source, update applied to {stand} for this item");
            return;
        }
        if (existing is null && Placeholder.IsPlaceholder(xref) &&
            SourceMatcher.FindExact(state.Doc, Title!, Auth, Publ) is { } sameDocument)
        {
            state.MintedXrefs[xref] = sameDocument.Xref!;
            log.Add($"{Kind} {xref}: already recorded as {sameDocument.Xref}; reused, not created");
            return;
        }
        if (existing is null)
        {
            string realXref = state.MintIfPlaceholder("S", xref);
            var rec = new GedRecord(0, realXref, "SOUR", "");
            if (Auth is { Length: > 0 }) NodeBuilder.Attach(rec, NodeBuilder.NewNode(1, "AUTH", Auth));
            NodeBuilder.Attach(rec, NodeBuilder.NewNode(1, "TITL", Title!));
            if (Publ is { Length: > 0 }) NodeBuilder.Attach(rec, NodeBuilder.NewNode(1, "PUBL", Publ));
            if (Abbr is { Length: > 0 }) NodeBuilder.Attach(rec, NodeBuilder.NewNode(1, "ABBR", Abbr));
            if (Note != "")
                NodeBuilder.Attach(rec, NodeBuilder.NoteNode(1, Note ?? ComposedSourceNote.Compose(Title!, Publ, Url)));
            state.AddRecord("SOUR", rec);
            log.Add($"{Kind} {realXref}: created");
            return;
        }

        var changes = new List<string>();
        ApplyFields(existing, changes);
        if (AllCitations && changes.Count > 0)
            changes.Add($"for all {SharedSourceCopier.CitingStructures(state.Doc, xref)} citing structures");

        if (changes.Count > 0) { state.Mutated(); state.Touch(existing); }
        log.Add(changes.Count > 0
            ? $"{Kind} {xref}: updated ({string.Join("; ", changes)})"
            : $"{Kind} {xref}: no-op (already matches)");
    }

    /// <summary>
    /// Write the fields this op supplies onto <paramref name="existing"/>, listing what changed. An empty
    /// auth, publ, abbr, url or note clears the field. url lives in the source's composed NOTE, which follows title and publ;
    /// a NOTE worded otherwise is rewritten only for a url.
    /// </summary>
    internal void ApplyFields(GedRecord existing, List<string> changes)
    {
        string held = existing.FirstChild("NOTE")?.FullValue() ?? "";
        string? heldPubl = existing.FirstChild("PUBL")?.FullValue();
        string heldTitle = existing.FirstChild("TITL")?.Value ?? "";
        bool composedNote = held.Length == 0 || ComposedSourceNote.Restates(held, heldTitle, heldPubl);
        bool retitled = held.Length > 0 && Title is not null && Title != heldTitle;

        if (Auth is not null) UpsertOptional(existing, "AUTH", Auth, at: 0, changes);
        if (Title is not null)
            UpsertField(existing, "TITL", Title, at: existing.FirstChild("AUTH") is null ? 0 : 1, changes);
        if (Publ is not null) UpsertOptional(existing, "PUBL", Publ, at: null, changes);
        if (Abbr is not null) UpsertOptional(existing, "ABBR", Abbr, at: null, changes);

        if (Note is not null) { ReplaceNote(existing, Note, changes); return; }

        if (Title is not null && !composedNote) RetitleImportedNote(existing.FirstChild("NOTE")!, heldTitle, changes);

        bool noteFollows = composedNote && (Publ is not null || retitled);
        if ((Url is not null || noteFollows) && existing.FirstChild("TITL")?.Value is { } title)
        {
            string note = ComposedSourceNote.Compose(title, Publ ?? heldPubl, Url ?? SourceNoteUrl.Find(held));
            UpsertField(existing, "NOTE", note, at: null, changes);
        }
    }

    private static void ReplaceNote(GedRecord source, string note, List<string> changes)
    {
        var held = source.FirstChild("NOTE");
        string? was = held?.FullValue();
        if (note.Length == 0)
        {
            if (held is null) return;
            source.Children.Remove(held);
            changes.Add($"NOTE '{was}' removed");
            return;
        }
        if (was == NodeBuilder.NormalizeText(note)) return;
        if (held is null) NodeBuilder.Attach(source, NodeBuilder.NoteNode(1, note));
        else NodeBuilder.SetNoteText(held, note);
        changes.Add(was is null ? $"NOTE added '{note}'" : $"NOTE '{was}' → '{note}'");
    }

    // An imported NOTE is a worded citation whose first line quotes the title.
    private void RetitleImportedNote(GedRecord note, string heldTitle, List<string> changes)
    {
        string? quoted = new[] { Title!, heldTitle }
            .FirstOrDefault(t => t.Length > 0 && note.Value.Contains(t, StringComparison.OrdinalIgnoreCase));
        if (quoted is null) return;

        string retitled = note.Value.Replace(quoted, Title!, StringComparison.OrdinalIgnoreCase);
        if (retitled == note.Value) return;
        changes.Add($"NOTE '{note.Value}' → '{retitled}'");
        note.SetValue(retitled);
    }

    // An empty value removes the field.
    private static void UpsertOptional(GedRecord source, string tag, string value, int? at, List<string> changes)
    {
        if (value.Length > 0) { UpsertField(source, tag, value, at, changes); return; }
        if (source.FirstChild(tag) is not { } held) return;
        source.Children.Remove(held);
        changes.Add($"{tag} '{held.Value}' removed");
    }

    private static void UpsertField(GedRecord source, string tag, string value,
                                    int? at, List<string> changes)
    {
        var field = source.FirstChild(tag);
        if (field is null)
        {
            NodeBuilder.Attach(source, NodeBuilder.NewNode(1, tag, value), at);
            changes.Add($"{tag} added '{value}'");
        }
        else if (field.Value != value)
        {
            changes.Add($"{tag} '{field.Value}' → '{value}'");
            field.SetValue(value);
        }
    }
}

/// <summary>
/// Delete for the Source noun. Refuses to delete a source any structure still
/// cites — deletion never silently orphans provenance. Absent → no-op.
/// </summary>
public sealed class DeleteSourceOp : ChangeOp
{
    public override string Kind => "deleteSource";

    public required string Xref { get; init; }

    internal static DeleteSourceOp Read(JsonElement el) => new()
    {
        Xref = JsonRead.Req(el, "xref", "deleteSource"),
    };

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        var existing = ctx.Existing(Xref);
        if (existing is null) return;   // no-op at apply time
        if (existing.Tag != "SOUR") { errors.Add($"{Kind} {Xref}: not a SOUR record"); return; }

        int references = SourceCitations.Count(ctx.RecordsOfType("INDI")
            .Concat(ctx.RecordsOfType("FAM"))
            .Concat(ctx.RecordsOfType("SOUR")), Xref);
        if (references > 0)
            errors.Add($"{Kind} {Xref}: still cited {references} time(s); remove the citations first");
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        var existing = state.Doc.ByXref.GetValueOrDefault(Xref);
        if (existing is null)
        {
            log.Add($"{Kind} {Xref}: no-op (absent)");
            return;
        }
        state.RemoveRecord(existing);
        log.Add($"{Kind} {Xref}: deleted");
    }
}

/// <summary>Counts <c>SOUR</c> citation pointers naming a given source xref, shared by
/// <see cref="DeleteSourceOp"/>'s still-cited guard and <see cref="ChangesetApplier"/>'s
/// post-apply orphan-source check.</summary>
internal static class SourceCitations
{
    public static int Count(IEnumerable<GedRecord> roots, string xref) =>
        roots.Sum(r => CountIn(r, xref));

    private static int CountIn(GedRecord node, string xref) =>
        node.Children.Sum(c => (c.Tag == "SOUR" && c.Value == xref ? 1 : 0) + CountIn(c, xref));
}
