using System.Text.Json;

namespace GedCore.Apply;

/// <summary>
/// Delete for a citation's quoted text: removes the DATA.TEXT of exactly one held citation, selected by its
/// structure, source, page, grade and current text, and changes nothing else. Unlike the other deletes, a
/// selector that matches no citation, or several, is refused: the op names one quotation the tree holds.
/// </summary>
public sealed class DeleteCitationTextOp : ChangeOp
{
    public override string Kind => "deleteCitationText";

    public required string Record { get; init; }
    public string? Fact { get; init; }
    public FactMatch? Match { get; init; }
    public string? Note { get; init; }
    public bool RecordLevel { get; init; }
    public required string Source { get; init; }

    /// <summary>The citation's page; null selects a citation with none.</summary>
    public string? Page { get; init; }

    /// <summary>The citation's grade; null selects a citation with none.</summary>
    public int? Quay { get; init; }

    /// <summary>The citation's current text, exactly as held.</summary>
    public required string Text { get; init; }

    internal static DeleteCitationTextOp Read(JsonElement el) => new()
    {
        Record = JsonRead.Req(el, "record", "deleteCitationText"),
        Fact = JsonRead.Str(el, "fact"),
        Match = FactMatch.Read(el, "match"),
        Note = JsonRead.Str(el, "note"),
        RecordLevel = JsonRead.Bool(el, "recordLevel"),
        Source = JsonRead.Req(el, "source", "deleteCitationText"),
        Page = JsonRead.Str(el, "page"),
        Quay = JsonRead.Int(el, "quay"),
        Text = JsonRead.Req(el, "text", "deleteCitationText"),
    };

    private CitationAddress Address => new(Record, Fact, Match, Note, RecordLevel);
    private string Context => $"{Address.Context(Kind)}: citation {Source}{(Page is null ? "" : $" ({Page})")}";

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        if (OpChecks.RejectVoid(Context, Record, errors)) return;
        var target = ctx.Existing(Record);
        if (target is null) { errors.Add($"{Context}: target not in file; a quotation is removed only from a held record"); return; }
        int before = errors.Count;
        Address.ValidateShape(ctx, Context, errors);
        if (Source == GedRecord.VoidPointer)
            errors.Add($"{Context}: a {GedRecord.VoidPointer} citation holds only commentary and quotes nothing");
        if (Text.Trim().Length == 0)
            errors.Add($"{Context}: \"text\" is blank; name the text the citation holds");
        if (errors.Count > before) return;
        if (Select(target, out _) is { } problem) errors.Add($"{Context}: {problem}");
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        var target = state.Doc.ByXref[state.Resolve(Record)];
        if (Select(target, out var text) is { } problem)
            throw new InvalidOperationException($"{Context}: {problem}");

        var data = text!.Parent!;
        data.Children.Remove(text);
        if (data.Children.Count == 0 && data.Value.Length == 0) data.Parent!.Children.Remove(data);
        state.Mutated();
        state.Touch(target);
        log.Add($"{Context}: TEXT removed ({Text.Length} chars)");
    }

    // The one TEXT node the selector names, or why there is not exactly one.
    private string? Select(GedRecord target, out GedRecord? text)
    {
        text = null;
        if (Fact is not null && Resolve.Fact(target, Fact, Match) is { Ambiguous: true } ambiguous)
            return $"ambiguous — {ambiguous.MatchCount} {Fact} facts match; refine \"match\"";
        if (Address.Resolve(target) is not { } structure) return Address.MissingStructure;

        var held = Resolve.CitationsOnStructure(structure, Source)
            .Where(c => c.FirstChild("PAGE")?.Value == Page && CitationReconciler.QuayOf(c) == Quay).ToList();
        string wanted = NodeBuilder.NormalizeText(Text);
        var quoting = held.SelectMany(TextsOf).Where(t => t.FullValue() == wanted).ToList();
        if (quoting.Count == 1)
        {
            text = quoting[0];
            return null;
        }
        if (quoting.Count > 1) return $"{quoting.Count} citations {Selector} quote that text; the op removes exactly one";
        return held.Count == 0
            ? $"no citation {Selector} is held"
            : $"the citation {Selector} holds a different text";
    }

    private string Selector => $"of {Source} {(Page is null ? "with no page" : $"on page \"{Page}\"")} {(Quay is null ? "with no QUAY" : $"at QUAY {Quay}")}";

    internal static IEnumerable<GedRecord> TextsOf(GedRecord citation) =>
        citation.ChildrenByTag("DATA").SelectMany(d => d.ChildrenByTag("TEXT"));
}
