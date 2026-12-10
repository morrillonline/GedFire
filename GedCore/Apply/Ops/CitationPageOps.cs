using System.Text.Json;

namespace GedCore.Apply;

/// <summary>
/// Delete for a part of a citation's page: rewrites the PAGE of exactly one held citation, selected as
/// <see cref="DeleteCitationTextOp"/> selects one by its structure, source, page and grade, to that page without
/// <see cref="Part"/>, and changes nothing else. Refused when the part is not in the page exactly once, when the page
/// would be left blank, or when the selector matches no citation or several.
/// </summary>
public sealed class DeleteCitationPagePartOp : ChangeOp
{
    public override string Kind => "deleteCitationPagePart";

    public required string Record { get; init; }
    public string? Fact { get; init; }
    public FactMatch? Match { get; init; }
    public string? Note { get; init; }
    public bool RecordLevel { get; init; }
    public required string Source { get; init; }

    /// <summary>The citation's page, exactly as held.</summary>
    public required string Page { get; init; }

    /// <summary>The citation's grade; null selects a citation with none.</summary>
    public int? Quay { get; init; }

    /// <summary>The text the op removes from the page, separator included; it occurs there exactly once.</summary>
    public required string Part { get; init; }

    /// <summary>The page the citation is left with.</summary>
    public string NewPage
    {
        get
        {
            int at = Page.IndexOf(Part, StringComparison.Ordinal);
            return at < 0 ? Page : Page.Remove(at, Part.Length);
        }
    }

    internal static DeleteCitationPagePartOp Read(JsonElement el) => new()
    {
        Record = JsonRead.Req(el, "record", "deleteCitationPagePart"),
        Fact = JsonRead.Str(el, "fact"),
        Match = FactMatch.Read(el, "match"),
        Note = JsonRead.Str(el, "note"),
        RecordLevel = JsonRead.Bool(el, "recordLevel"),
        Source = JsonRead.Req(el, "source", "deleteCitationPagePart"),
        Page = JsonRead.Req(el, "page", "deleteCitationPagePart"),
        Quay = JsonRead.Int(el, "quay"),
        Part = JsonRead.Req(el, "part", "deleteCitationPagePart"),
    };

    private CitationAddress Address => new(Record, Fact, Match, Note, RecordLevel);
    private string Context => $"{Address.Context(Kind)}: citation {Source} ({Page})";

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        if (OpChecks.RejectVoid(Context, Record, errors)) return;
        var target = ctx.Existing(Record);
        if (target is null) { errors.Add($"{Context}: target not in file; a page is rewritten only on a held record"); return; }
        int before = errors.Count;
        Address.ValidateShape(ctx, Context, errors);
        if (Source == GedRecord.VoidPointer)
            errors.Add($"{Context}: a {GedRecord.VoidPointer} citation holds only commentary and has no page");
        if (PartProblem() is { } problem) errors.Add($"{Context}: {problem}");
        if (errors.Count > before) return;
        if (Select(target, out _) is { } missing) errors.Add($"{Context}: {missing}");
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        var target = state.Doc.ByXref[state.Resolve(Record)];
        if (Select(target, out var citation) is { } problem)
            throw new InvalidOperationException($"{Context}: {problem}");

        citation!.FirstChild("PAGE")!.SetValue(NewPage);
        state.Mutated();
        state.Touch(target);
        log.Add($"{Context}: PAGE → \"{NewPage}\" ({Part.Length} chars removed)");
    }

    private string? PartProblem()
    {
        if (Part.Trim().Length == 0) return "\"part\" is blank; name the text to remove from the page";
        int first = Page.IndexOf(Part, StringComparison.Ordinal);
        if (first < 0) return $"the page does not contain \"{Part}\"";
        if (Page.IndexOf(Part, first + 1, StringComparison.Ordinal) >= 0)
            return $"the page contains \"{Part}\" more than once; the op removes one part";
        return NewPage.Trim().Length == 0 ? "removing the part would leave the page empty" : null;
    }

    // The one citation the selector names, or why there is not exactly one.
    private string? Select(GedRecord target, out GedRecord? citation)
    {
        citation = null;
        var structures = Address.Structures(target);
        if (structures.Count == 0) return Address.MissingStructure;

        var held = CitationSelection.Selected(structures, Source, Page, Quay);
        string selector = CitationSelection.Describe(Source, Page, Quay) + CitationSelection.Across(structures, Fact);
        if (held.Count == 1)
        {
            citation = held[0];
            return null;
        }
        return held.Count == 0
            ? $"no citation {selector} is held"
            : $"{held.Count} citations {selector} are held; the op rewrites exactly one";
    }
}
