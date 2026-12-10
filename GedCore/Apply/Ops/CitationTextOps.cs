using System.Text.Json;

namespace GedCore.Apply;

/// <summary>
/// Delete for a citation's quoted text: removes the DATA.TEXT of exactly one held citation, selected by its
/// structure, source, page, grade and current text, and changes nothing else. Unlike the other deletes, a
/// selector that matches no citation, or several, is refused: the op names one quotation the tree holds. When no
/// value, date and place single out the fact, the citation is sought across every fact the selector matches.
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

    // The one TEXT node the selector names, or why there is not exactly one. A fact selector that matches several facts
    // is searched across them all, so the citation's own fields and text pick it out.
    private string? Select(GedRecord target, out GedRecord? text)
    {
        text = null;
        var structures = Address.Structures(target);
        if (structures.Count == 0) return Address.MissingStructure;

        var held = CitationSelection.Selected(structures, Source, Page, Quay);
        string wanted = NodeBuilder.NormalizeText(Text);
        var quoting = held.SelectMany(TextsOf).Where(t => t.FullValue() == wanted).ToList();
        if (quoting.Count == 1)
        {
            text = quoting[0];
            return null;
        }
        string where = CitationSelection.Across(structures, Fact);
        if (quoting.Count > 1) return $"{quoting.Count} citations {Selector}{where} quote that text; the op removes exactly one";
        return held.Count == 0
            ? $"no citation {Selector}{where} is held"
            : $"the citation {Selector}{where} holds a different text";
    }

    private string Selector => CitationSelection.Describe(Source, Page, Quay);

    internal static IEnumerable<GedRecord> TextsOf(GedRecord citation) =>
        citation.ChildrenByTag("DATA").SelectMany(d => d.ChildrenByTag("TEXT"));
}

/// <summary>The held citations an op that names one citation by its own fields selects among.</summary>
internal static class CitationSelection
{
    /// <summary>The citations of <paramref name="source"/> on the structures with exactly this page and grade.</summary>
    public static List<GedRecord> Selected(IEnumerable<GedRecord> structures, string source, string? page, int? quay) =>
        [.. structures.SelectMany(s => Resolve.CitationsOnStructure(s, source))
            .Where(c => c.FirstChild("PAGE")?.Value == page && CitationReconciler.QuayOf(c) == quay)];

    public static string Describe(string source, string? page, int? quay) =>
        $"of {source} {(page is null ? "with no page" : $"on page \"{page}\"")} {(quay is null ? "with no QUAY" : $"at QUAY {quay}")}";

    public static string Across(IReadOnlyList<GedRecord> structures, string? fact) =>
        structures.Count > 1 ? $" across the {structures.Count} {fact} facts the selector matches" : "";
}
