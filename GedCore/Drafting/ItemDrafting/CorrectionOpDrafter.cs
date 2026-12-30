using System.Text.Json.Nodes;
using static GedCore.Drafting.ItemDrafting.DraftOps;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>Drafts the corrections of held citations and source records.</summary>
internal sealed class CorrectionOpDrafter(IRecordHistory history)
{
    public IEnumerable<JsonObject> CorrectionOps(IReadOnlyList<DraftFinding> group, List<DraftDecision> decisions)
    {
        foreach (var finding in group)
            foreach (var correction in finding.Corrections)
            {
                var op = correction.Kind == DraftCorrection.CorrectSource ? SourceOp(correction) : CitationOp(correction, decisions, finding.Id);
                if (op is null) continue;
                decisions.Add(new DraftDecision(DraftDecisionKinds.Resolved,
                    $"{correction.Kind} of {correction.Source}{(correction.Record.Length > 0 ? $" on {correction.Record}" : "")}: {correction.Reason}",
                    [finding.Id]));
                yield return Backed(op, [finding.Id]);
            }
    }

    static JsonObject SourceOp(DraftCorrection correction)
    {
        var op = new JsonObject { ["op"] = "createOrUpdateSource", ["xref"] = correction.Source };
        Set(op, "auth", correction.Author);
        Set(op, "title", correction.Title);
        Set(op, "publ", correction.Publication);
        Set(op, "abbr", correction.Abbr);
        Set(op, "note", correction.SourceNote);
        op["allCitations"] = true;
        return op;
    }

    // A correction of a citation the tree does not hold drafts nothing: the removal would do nothing and the comment would fail.
    JsonObject? CitationOp(DraftCorrection correction, List<DraftDecision> decisions, string finding)
    {
        string? note = correction.Note is null ? null : NoteText(correction, decisions, finding);
        if (correction.Note is not null && note is null) return null;
        var resolved = correction with { Note = note };
        if (!Held(resolved))
        {
            decisions.Add(new DraftDecision(DraftDecisionKinds.Open,
                $"{correction.Record} holds no such citation of {correction.Source}, so nothing was drafted for it", [finding]));
            return null;
        }

        string? text = null;
        if (correction.Kind == DraftCorrection.CorrectText && (text = CorrectedText(resolved, decisions, finding)) is null) return null;

        bool removal = correction.Kind == DraftCorrection.RemoveCitation;
        var op = new JsonObject { ["op"] = removal ? "deleteCitation" : "createOrUpdateCitation", ["record"] = correction.Record };
        Set(op, "fact", correction.Fact);
        if (correction.Date is not null || correction.Place is not null)
        {
            var match = new JsonObject();
            Set(match, "date", correction.Date);
            Set(match, "place", correction.Place);
            op["match"] = match;
        }
        Set(op, "note", note);
        if (correction.RecordLevel) op["recordLevel"] = true;
        var citation = removal ? op : new JsonObject();
        if (text is not null && HeldAt(resolved)!.First(c => Selects(resolved, c) && c.HeldText?.Contains(resolved.OldText!, StringComparison.Ordinal) == true) is var target)
            resolved = resolved with { Page = target.Page, Quay = target.Quay };
        citation["source"] = correction.Source;
        Set(citation, "page", resolved.Page);
        if (resolved.Quay is { } quay) citation["quay"] = quay;
        Set(citation, "commentary", correction.Commentary);
        if (text is not null)
        {
            citation["dataText"] = text;
            op["citations"] = new JsonArray(citation);
        }
        else if (!removal)
        {
            // Naming the held page as the one replaced refuses the op when no citation holds it.
            citation["replacesPage"] = correction.Page ?? "";
            op["citations"] = new JsonArray(citation);
        }
        return op;
    }

    // The one selected citation that holds the old words once, with them replaced.
    string? CorrectedText(DraftCorrection correction, List<DraftDecision> decisions, string finding)
    {
        var holding = (HeldAt(correction) ?? [])
            .Where(c => Selects(correction, c) && c.HeldText is { } held && Occurrences(held, correction.OldText!) == 1)
            .Select(c => c.HeldText!)
            .Distinct()
            .ToList();
        string? corrected = holding.Count == 1 ? holding[0].Replace(correction.OldText!, correction.NewText, StringComparison.Ordinal) : null;
        if (corrected is not null && !corrected.Contains('\n')) return corrected;
        decisions.Add(new DraftDecision(DraftDecisionKinds.Open,
            corrected is null
                ? $"{holding.Count} citations of {correction.Source} on {correction.Record} hold \"{correction.OldText}\" exactly once, so nothing was drafted for it"
                : $"the text of {correction.Source} on {correction.Record} runs over several lines, which a changeset cannot write, so nothing was drafted for it",
            [finding]));
        return null;
    }

    static int Occurrences(string text, string part) => text.Split(part, StringSplitOptions.None).Length - 1;

    static bool Selects(DraftCorrection correction, ExistingCitation held) =>
        held.Source == correction.Source
        && (correction.Page is null || held.Page == correction.Page)
        && (correction.Quay is null || held.Quay == correction.Quay);

    bool Held(DraftCorrection correction) =>
        correction.Source == DraftReferences.Void
        || HeldAt(correction) is not { } held
        || held.Any(c => Selects(correction, c));

    // A fact's citations come from its instances, except a name's and a note's, which only the lookup's own list holds.
    IReadOnlyList<ExistingCitation>? HeldAt(DraftCorrection at) =>
        at.Fact is null or "NAME" || at.Note is not null
            ? history.CitationsOn(at)
            : [.. history.FactsOn(at.Record, at.Fact)
                .Where(f => (at.Date is null || f.Date is not null && Specificity.SameDate(f.Date, at.Date))
                         && (at.Place is null || f.Place is not null && Specificity.SamePlace(f.Place, at.Place)))
                .SelectMany(f => f.Citations)];

    // The full text of the one note that starts with the words given; the words themselves where the notes are not known.
    string? NoteText(DraftCorrection correction, List<DraftDecision> decisions, string finding)
    {
        IReadOnlyList<string>? notes = correction.Fact switch
        {
            null => history.NotesOn(correction.Record),
            "NAME" => [.. history.NameTextsOn(correction.Record).Where(t => t.Kind == PrintedNameTextKind.NameNote).Select(t => t.HeldText)],
            _ => null,
        };
        if (notes is null) return correction.Note;
        var found = notes.Where(n => n.StartsWith(correction.Note!, StringComparison.Ordinal)).ToList();
        if (found.Count == 1) return found[0];
        decisions.Add(new DraftDecision(DraftDecisionKinds.Open,
            $"{found.Count} notes on {correction.Record} start with \"{correction.Note}\", so nothing was drafted for it", [finding]));
        return null;
    }

    static void Set(JsonObject node, string name, string? value)
    {
        if (value is not null) node[name] = value;
    }
}
