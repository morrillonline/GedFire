using System.Text.Json;

namespace GedCore.Apply;

/// <summary>
/// Which structure's citations a citation op addresses: one fact on the
/// record, one note on the record or under a fact (named by its exact text), or — when the
/// op says "recordLevel" — a person's or family's own citations (on a FAM, the
/// relationship provenance the spouse, child and parent ops write).
/// </summary>
internal sealed record CitationAddress(string Record, string? Fact, FactMatch? Match, string? Note, bool RecordLevel)
{
    private const int NoteExcerptLength = 30;

    public string Context(string kind)
    {
        if (Fact is not null) return $"{kind} {Fact} on {Record}";
        if (Note is null) return $"{kind} on {Record} (record level)";
        string excerpt = Note.Length > NoteExcerptLength ? Note[..NoteExcerptLength] + "…" : Note;
        return $"{kind} on {Record} (note \"{excerpt}\")";
    }

    /// <summary>Selector problems that need no document: not one selector (a note may name its fact), or a record-level address on a non-family.</summary>
    public void ValidateShape(ResolutionContext ctx, string context, List<string> errors)
    {
        int selectors = (Fact is null && Note is null ? 0 : 1) + (RecordLevel ? 1 : 0);
        if (selectors == 0)
            errors.Add($"{context}: name the \"fact\" or \"note\" to cite, or set \"recordLevel\": true to address the record's own citations");
        else if (selectors > 1)
            errors.Add($"{context}: \"recordLevel\" takes neither \"fact\" nor \"note\"");
        if (Match is not null && Fact is null)
            errors.Add($"{context}: \"match\" selects a fact; omit it, or name the fact");
        if (RecordLevel && Fact is null && Note is null && !ctx.HoldsFacts(Record))
            errors.Add($"{context}: \"recordLevel\" addresses a person's or family's own citations; " +
                       $"{Record} is neither");
    }

    /// <summary>The structure carrying the citations, or null when the named fact or note is absent.</summary>
    public GedRecord? Resolve(GedRecord record)
    {
        if (Note is null) return Fact is null ? record : Apply.Resolve.Fact(record, Fact, Match).Fact;
        var notes = Notes(record);
        return Fact is null || notes.Count == 1 ? notes.FirstOrDefault() : null;
    }

    private List<GedRecord> Notes(GedRecord record)
    {
        string text = NodeBuilder.NormalizeText(Note!);
        IEnumerable<GedRecord> parents = Fact is null ? [record] : Apply.Resolve.Facts(record, Fact, Match);
        return [.. parents.SelectMany(p => p.ChildrenByTag("NOTE")).Where(n => n.FullValue() == text)];
    }

    /// <summary>Whether the address names more than the one structure it must.</summary>
    public bool IsAmbiguous(GedRecord record) =>
        Fact is not null && (Note is null ? Apply.Resolve.Fact(record, Fact, Match).Ambiguous : Notes(record).Count > 1);

    /// <summary>
    /// Every structure the address can name: each fact of the tag that passes "match" (so several when the selector is
    /// ambiguous), or the one note or record. An op that selects one citation by its own fields searches them all.
    /// </summary>
    public IReadOnlyList<GedRecord> Structures(GedRecord record)
    {
        if (Note is null && Fact is not null) return Apply.Resolve.Facts(record, Fact, Match);
        return Resolve(record) is { } structure ? [structure] : [];
    }

    public string MissingStructure =>
        Note is not null
            ? "no note has that text (createOrUpdateNote creates one)"
            : "no such fact — a citation cannot create its fact (use createOrUpdateVital to assert it)";
}

/// <summary>
/// CreateOrUpdate for the Citation noun: attach source citation(s) to a fact
/// or note that already exists (a citation cannot create what it cites), or —
/// with neither named — to a person or family record itself. Key: (record, structure,
/// source xref). Source absent on the structure → add; present with identical
/// fields → no-op; present with differing fields → update in place.
/// </summary>
public sealed class CreateOrUpdateCitationOp : ChangeOp
{
    public override string Kind => "createOrUpdateCitation";

    public required string Record { get; init; }
    public string? Fact { get; init; }
    public FactMatch? Match { get; init; }
    public string? Note { get; init; }
    public bool RecordLevel { get; init; }
    public IReadOnlyList<Citation> Citations { get; init; } = [];

    internal override IEnumerable<string> CitedSources => Citations.Select(c => c.Source);

    internal static CreateOrUpdateCitationOp Read(JsonElement el) => new()
    {
        Record = JsonRead.Req(el, "record", "createOrUpdateCitation"),
        Fact = JsonRead.Str(el, "fact"),
        Match = FactMatch.Read(el, "match"),
        Note = JsonRead.Str(el, "note"),
        RecordLevel = JsonRead.Bool(el, "recordLevel"),
        Citations = Citation.ReadAll(el),
    };

    private CitationAddress Address => new(Record, Fact, Match, Note, RecordLevel);
    private string Context => Address.Context(Kind);

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        if (OpChecks.RejectVoid(Context, Record, errors)) return;
        if (!ctx.Known(Record)) { errors.Add($"{Context}: target not in file"); return; }
        OpChecks.RejectFamilyEventOnPerson(ctx, Context, Record, Fact, errors);
        if (Citations.Count == 0) errors.Add($"{Context}: at least one citation is required");
        OpChecks.CitationsValid(ctx, Context, Citations, errors);
        Address.ValidateShape(ctx, Context, errors);

        var target = ctx.Existing(Record);
        if (target is null || (Fact is null && Note is null)) return;
        if (Address.IsAmbiguous(target))
            errors.Add($"{Context}: ambiguous — several {Fact} facts match; refine \"match\"{Handles.Choices(target, Fact)}");
        else if (Address.Resolve(target) is null)
            errors.Add($"{Context}: {Address.MissingStructure}{Handles.Choices(target, Note is null ? Fact : null)}");
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        var target = state.Doc.ByXref[state.Resolve(Record)];
        var citations = state.ResolveCitations(Citations);
        // validation guarantees resolution except on records created earlier
        // in this run, which it could not inspect — fail before any write
        var structure = Address.Resolve(target)
            ?? throw new InvalidOperationException($"{Context}: {Address.MissingStructure} on the record as applied");

        var changes = CitationReconciler.Upsert(state, structure, citations, Context);

        log.Add(changes.Count > 0
            ? $"{Context}: {string.Join("; ", changes)}"
            : $"{Context}: no-op (already cited identically)");
    }
}

/// <summary>
/// Delete for the Citation noun: remove one source's citation from a fact, a
/// note, or a family record itself. Absent structure or absent citation →
/// no-op. When the structure cites the source on several pages, "page" says
/// which citation to remove; "text" selects the one that holds that DATA.TEXT,
/// sought across every fact the selector matches.
/// </summary>
public sealed class DeleteCitationOp : ChangeOp
{
    public override string Kind => "deleteCitation";

    public required string Record { get; init; }
    public string? Fact { get; init; }
    public FactMatch? Match { get; init; }
    public string? Note { get; init; }
    public bool RecordLevel { get; init; }
    public required string Source { get; init; }
    public string? Page { get; init; }

    /// <summary>Which citation to remove when the structure cites the source's page at several grades.</summary>
    public int? Quay { get; init; }

    /// <summary>Selects which commentary-only (<see cref="GedRecord.VoidPointer"/>) citation to remove, by its exact text.</summary>
    public string? Commentary { get; init; }

    /// <summary>Selects the citation whose DATA.TEXT is exactly this, as held.</summary>
    public string? Text { get; init; }

    internal static DeleteCitationOp Read(JsonElement el) => new()
    {
        Record = JsonRead.Req(el, "record", "deleteCitation"),
        Fact = JsonRead.Str(el, "fact"),
        Match = FactMatch.Read(el, "match"),
        Note = JsonRead.Str(el, "note"),
        RecordLevel = JsonRead.Bool(el, "recordLevel"),
        Source = JsonRead.Req(el, "source", "deleteCitation"),
        Page = JsonRead.Str(el, "page"),
        Quay = JsonRead.Int(el, "quay"),
        Commentary = JsonRead.Str(el, "commentary"),
        Text = JsonRead.Str(el, "text"),
    };

    private bool RemovesCommentary => Source == GedRecord.VoidPointer;

    private CitationAddress Address => new(Record, Fact, Match, Note, RecordLevel);
    private string Context => Address.Context(Kind);

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        if (OpChecks.RejectVoid(Context, Record, errors)) return;
        if (!ctx.Known(Record)) { errors.Add($"{Context}: target not in file"); return; }
        Address.ValidateShape(ctx, Context, errors);
        if (RemovesCommentary != (Commentary is not null))
        {
            errors.Add(RemovesCommentary
                ? $"{Context}: a {GedRecord.VoidPointer} citation is selected by its \"commentary\" text"
                : $"{Context}: \"commentary\" selects a {GedRecord.VoidPointer} citation; to remove a source's citation name its page");
            return;
        }
        if (RemovesCommentary)
        {
            if (Text is not null) errors.Add($"{Context}: a {GedRecord.VoidPointer} citation holds no text; select it by its \"commentary\"");
            return;
        }

        var target = ctx.Existing(Record);
        if (target is null) return;
        if (Text is not null)
        {
            if (Text.Trim().Length == 0) errors.Add($"{Context}: \"text\" is blank; name the text the citation holds");
            else if (Holding(target, Source) is { Count: > 1 } holding) errors.Add(AmbiguousText(holding.Count));
            return;
        }
        if (Address.IsAmbiguous(target))
        {
            errors.Add($"{Context}: ambiguous — multiple {Fact} facts match; refine \"match\"{Handles.Choices(target, Fact)}");
            return;
        }
        if (Fact is null && Note is null && !ctx.HoldsFacts(Record)) return;   // shape error already reported
        if (Address.Resolve(target) is { } structure && Selected(Resolve.CitationsOnStructure(structure, Source)).Count > 1)
            errors.Add(AmbiguousCitation(Resolve.CitationsOnStructure(structure, Source)));
    }

    // The citations of the source the page and grade select; a selector not given selects them all.
    private List<GedRecord> Selected(IReadOnlyList<GedRecord> cited) =>
        [.. cited.Where(c => (Page is null || (c.FirstChild("PAGE")?.Value ?? "") == Page)
                             && (Quay is null || c.FirstChild("QUAY")?.Value == Quay.Value.ToString()))];

    // The selected citations, across every structure the address names, that hold the text.
    private List<GedRecord> Holding(GedRecord target, string source)
    {
        string wanted = NodeBuilder.NormalizeText(Text!);
        return [.. Selected([.. Address.Structures(target).SelectMany(s => Resolve.CitationsOnStructure(s, source))])
            .Where(c => DeleteCitationTextOp.TextsOf(c).Any(t => t.FullValue() == wanted))];
    }

    private string AmbiguousText(int count) =>
        $"{Context}: {count} citations of {Source} hold that text; add \"page\" or \"quay\" to say which to remove";

    private string AmbiguousCitation(IReadOnlyList<GedRecord> cited) =>
        $"{Context}: {Source} is cited {cited.Count} times " +
        $"(pages: {CitationReconciler.DescribePages(cited)}); add \"page\", and \"quay\" for a page cited at several grades, to say which to remove";

    internal override void Apply(ApplyState state, List<string> log)
    {
        // Source is compared against the actual written SOUR pointer value
        // (Resolve.CitationOnStructure), which is always the real xref — so
        // a placeholder naming a source created earlier in this same
        // changeset must be resolved before that comparison, the same as
        // any createOrUpdate op's citation source.
        var record = state.Resolve(Record);
        var source = state.Resolve(Source);
        var target = state.Doc.ByXref[record];
        if (Text is not null)
        {
            RemoveHolding(state, target, source, log);
            return;
        }
        var structure = Address.Resolve(target);
        if (RemovesCommentary)
        {
            RemoveCommentary(state, target, structure, log);
            return;
        }
        var cited = structure is null ? [] : Resolve.CitationsOnStructure(structure, source);
        var selected = Selected(cited);
        if (selected.Count > 1)
            throw new InvalidOperationException(AmbiguousCitation(cited));
        var citation = selected.FirstOrDefault();
        if (citation is null)
        {
            log.Add(cited.Count == 0
                ? $"{Context}: no-op ({source} not cited)"
                : $"{Context}: no-op ({source} not cited{(Page is null ? "" : $" on page \"{Page}\"")}{(Quay is null ? "" : $" at QUAY {Quay}")})");
            return;
        }
        structure!.Children.Remove(citation);
        state.Mutated();
        state.Touch(target);
        log.Add($"{Context}: removed citation {source}");
    }

    private void RemoveHolding(ApplyState state, GedRecord target, string source, List<string> log)
    {
        var holding = Holding(target, source);
        if (holding.Count > 1) throw new InvalidOperationException(AmbiguousText(holding.Count));
        if (holding.Count == 0)
        {
            log.Add($"{Context}: no-op (no citation of {source} holds that text)");
            return;
        }
        holding[0].Parent!.Children.Remove(holding[0]);
        state.Mutated();
        state.Touch(target);
        log.Add($"{Context}: removed citation {source}");
    }

    private void RemoveCommentary(ApplyState state, GedRecord target, GedRecord? structure, List<string> log)
    {
        var citation = structure is null ? null : CitationReconciler.CommentaryCitation(structure, Commentary!);
        if (citation is null)
        {
            log.Add($"{Context}: no-op (no such commentary)");
            return;
        }
        structure!.Children.Remove(citation);
        state.Mutated();
        state.Touch(target);
        log.Add($"{Context}: removed commentary");
    }
}
