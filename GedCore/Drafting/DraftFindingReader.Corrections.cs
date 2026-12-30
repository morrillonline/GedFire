using System.Text.Json;

namespace GedCore.Drafting;

public sealed partial class DraftFindingReader
{
    static readonly string[] CorrectionKinds = [DraftCorrection.RemoveCitation, DraftCorrection.CommentCitation, DraftCorrection.CorrectSource, DraftCorrection.CorrectText];
    static readonly string[] AddressFields = ["record", "fact", "date", "place", "note", "recordLevel", "page", "quay", "commentary"];
    static readonly string[] SourceFields = ["author", "title", "publication", "abbr", "sourceNote"];
    static readonly string[] TextFields = ["oldText", "newText"];

    DraftCorrection? ReadCorrection(JsonElement el, string path)
    {
        if (!IsObject(el, path, ["kind", "reason", "source", .. AddressFields, .. SourceFields, .. TextFields])) return null;
        int before = _errors.Count;
        string? kind = Choice(el, "kind", path, CorrectionKinds, required: true);
        string? reason = Text(el, "reason", path, required: true);
        string? source = Text(el, "source", path, required: true);
        if (kind is null || reason is null || source is null) return null;

        bool ofSource = kind == DraftCorrection.CorrectSource;
        string[] foreign = ofSource ? [.. AddressFields, .. TextFields]
            : kind == DraftCorrection.CorrectText ? [.. SourceFields, "commentary"]
            : [.. SourceFields, .. TextFields];
        foreach (string name in foreign.Where(name => el.TryGetProperty(name, out _)))
            _errors.Add($"{path}.{name} does not apply to a {kind} correction.");
        var correction = ofSource ? SourceCorrection(el, path, reason, source) : CitationCorrection(el, path, new DraftCorrection(kind, reason, source));
        return _errors.Count > before ? null : correction;
    }

    DraftCorrection SourceCorrection(JsonElement el, string path, string reason, string source)
    {
        if (!IsXref(source)) _errors.Add($"{path}.source must be the xref of a source the document holds, such as \"@S1@\".");
        var correction = new DraftCorrection(DraftCorrection.CorrectSource, reason, source)
        {
            Author = Clearable(el, "author", path), Title = Text(el, "title", path), Publication = Clearable(el, "publication", path),
            Abbr = Clearable(el, "abbr", path), SourceNote = Clearable(el, "sourceNote", path),
        };
        if (!SourceFields.Any(name => el.TryGetProperty(name, out _)))
            _errors.Add($"{path} corrects nothing; give one of {string.Join(", ", SourceFields)}.");
        return correction;
    }

    DraftCorrection CitationCorrection(JsonElement el, string path, DraftCorrection stated)
    {
        var correction = stated with
        {
            Record = Text(el, "record", path, required: true) ?? "",
            Fact = Text(el, "fact", path)?.ToUpperInvariant(),
            Date = Date(el, path),
            Place = Text(el, "place", path),
            Note = Text(el, "note", path),
            RecordLevel = ReadFlag(el, "recordLevel", path),
            Page = Text(el, "page", path),
            Quay = el.TryGetProperty("quay", out _) ? ReadQuay(el, path, "the held citation") : null,
            Commentary = Commentary(el, path),
            OldText = stated.Kind == DraftCorrection.CorrectText ? Text(el, "oldText", path, required: true) : null,
            NewText = stated.Kind == DraftCorrection.CorrectText ? Clearable(el, "newText", path) : null,
        };
        if (correction.Kind == DraftCorrection.CorrectText && (correction.NewText is null || correction.Source == DraftReferences.Void))
            _errors.Add($"{path} rewrites words of a held citation's text, so it needs newText and a source xref.");
        if (correction.RecordLevel == (correction.Fact is not null || correction.Note is not null))
            _errors.Add($"{path} names where the citation is held: fact, note (with fact for a note under one) or recordLevel.");
        if ((correction.Date is not null || correction.Place is not null) && correction.Fact is null)
            _errors.Add($"{path}.date and place select a fact; give fact.");
        bool voided = correction.Source == DraftReferences.Void;
        if (correction.Kind == DraftCorrection.CommentCitation && (correction.Commentary is null || voided))
            _errors.Add($"{path} comments on a held citation of a source, so it needs commentary and a source xref.");
        if (correction.Kind == DraftCorrection.RemoveCitation && voided != (correction.Commentary is not null))
            _errors.Add($"{path}: commentary selects a {DraftReferences.Void} citation to remove; a source's citation is selected by page.");
        return correction;
    }

    // Text that may be "", which clears the field.
    string? Clearable(JsonElement el, string name, string path) =>
        el.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString()!.Length == 0
            ? ""
            : Text(el, name, path);
}
