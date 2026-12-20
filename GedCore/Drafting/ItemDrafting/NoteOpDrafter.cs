using System.Text.Json.Nodes;
using GedCore.Apply;
using static GedCore.Drafting.ItemDrafting.DraftOps;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>A drafted note op and the record whose notes it changes.</summary>
internal sealed record NoteOp(string Record, JsonObject Op);

/// <summary>
/// Drafts a biography's note entries in order: each text entry is one biography note with exactly the author's text and only
/// its own cites; a replacement drops the old note's citations and keeps its place; a withdrawal deletes the note with its
/// citations. A source left cited nowhere goes too. Each note an entry names by the start of its text is written into the op
/// as its exact full text, so the reviewer sees the whole note and apply matches exact text. A withdrawal also reaches every
/// paragraph the person's name prints, wherever it is held, and each one left on a person the entries write for is reported.
/// </summary>
internal sealed class NoteOpDrafter(CitationBuilder citations, IRecordHistory history)
{
    const string NameTag = "NAME";

    readonly Dictionary<string, NoteSequence> _sequences = new(StringComparer.Ordinal);
    readonly Dictionary<string, PrintedTextSet> _printed = new(StringComparer.Ordinal);

    public IReadOnlyList<NoteOp> Draft(IReadOnlyList<DraftNote> notes, List<DraftDecision> decisions, List<string> errors)
    {
        var ops = new List<NoteOp>();
        for (int n = 0; n < notes.Count; n++)
        {
            var note = notes[n];
            var sequence = SequenceOf(note.Record);
            var op = note.IsWithdrawal
                ? Withdrawal(note, sequence, $"notes[{n}]", decisions, errors)
                : Written(note, sequence, $"notes[{n}]", decisions, errors);
            if (op is not null) ops.Add(new NoteOp(note.Record, op));
        }
        decisions.AddRange(StillPrinted(notes));
        return ops;
    }

    NoteSequence SequenceOf(string record)
    {
        if (!_sequences.TryGetValue(record, out var sequence))
            _sequences[record] = sequence = new NoteSequence(record, Placeholder.IsPlaceholder(record) ? [] : history.NotesOn(record));
        return sequence;
    }

    PrintedTextSet PrintedOn(string record)
    {
        if (!_printed.TryGetValue(record, out var printed))
            _printed[record] = printed = new PrintedTextSet(Placeholder.IsPlaceholder(record) ? [] : history.NameTextsOn(record));
        return printed;
    }

    // What prints as a note is withdrawn as a note: the start names one held note or one paragraph the name prints.
    JsonObject? Withdrawal(DraftNote note, NoteSequence sequence, string path, List<DraftDecision> decisions, List<string> errors)
    {
        var printed = PrintedOn(note.Record);
        var texts = printed.Starting(note.Match!);
        if (texts.Count == 0) return NoteWithdrawal(note, sequence, path, decisions, errors);

        var heldNotes = sequence.HeldStarting(note.Match!);
        string wanted = NoteSequence.Collapse(note.Match!);
        var wholeTexts = texts.Where(t => NoteSequence.Collapse(t.Text) == wanted).ToList();
        bool wholeNote = heldNotes.Any(n => NoteSequence.Collapse(n) == wanted);
        if (wholeNote && wholeTexts.Count == 0) return NoteWithdrawal(note, sequence, path, decisions, errors);

        var chosen = wholeTexts.Count == 1 && !wholeNote ? wholeTexts[0]
            : texts.Count == 1 && heldNotes.Count == 0 ? texts[0]
            : null;
        if (chosen is null)
        {
            var named = heldNotes.Select(n => $"the note \"{NoteSequence.Opening(n)}\"")
                .Concat(texts.Select(t => $"{t.Label} \"{NoteSequence.Opening(t.Text)}\""));
            errors.Add($"{path}.match: \"{note.Match}\" starts {heldNotes.Count + texts.Count} paragraphs on {note.Record}: " +
                       $"{string.Join("; ", named)}; quote more of the one you mean.");
            return null;
        }

        printed.Remove(chosen);
        decisions.Add(new DraftDecision(DraftDecisionKinds.Resolved,
            $"withdrawn: {chosen.Label} \"{NoteSequence.Opening(chosen.Text)}\" of {note.Record}, {note.Withdraw}", []));
        return NameTextWithdrawal(note.Record, chosen);
    }

    // A note under the name goes with its citations, as a person's note does. A citation that exists only to carry its
    // text goes whole; a real source's citation keeps its source and loses its text.
    static JsonObject NameTextWithdrawal(string record, PrintedNameText text)
    {
        if (text.Kind == PrintedNameTextKind.NameNote)
            return new JsonObject
            {
                ["op"] = "deleteNote", ["record"] = record, ["fact"] = NameTag, ["note"] = text.HeldText, ["deleteUncitedSources"] = true,
            };

        var op = new JsonObject
        {
            ["op"] = text.Kind == PrintedNameTextKind.PersonalNoteCitation ? "deleteCitation" : "deleteCitationText",
            ["record"] = record, ["fact"] = NameTag, ["source"] = text.Source,
        };
        if (text.Page is not null) op["page"] = text.Page;
        if (text.Quay is { } quay) op["quay"] = quay;
        op["text"] = text.HeldText;
        return op;
    }

    IEnumerable<DraftDecision> StillPrinted(IReadOnlyList<DraftNote> notes) =>
        from record in notes.Select(n => n.Record).Distinct(StringComparer.Ordinal)
        from text in PrintedOn(record).Remaining
        select new DraftDecision(DraftDecisionKinds.AlsoPrints,
            $"{record}'s page also prints {text.Label}: \"{NoteSequence.Opening(text.Text)}\"", []);

    static JsonObject? NoteWithdrawal(DraftNote note, NoteSequence sequence, string path, List<DraftDecision> decisions, List<string> errors)
    {
        if (sequence.FindHeld(note.Match!, out string? problem) is not { } index)
        {
            errors.Add($"{path}.match: {problem}.");
            return null;
        }

        string text = sequence.TextAt(index);
        sequence.Remove(index);
        decisions.Add(new DraftDecision(DraftDecisionKinds.Resolved,
            $"withdrawn: the note \"{NoteSequence.Opening(text)}\" on {note.Record}, {note.Withdraw}", []));
        return new JsonObject
        {
            ["op"] = "deleteNote", ["record"] = note.Record, ["note"] = text, ["deleteUncitedSources"] = true,
        };
    }

    JsonObject? Written(DraftNote note, NoteSequence sequence, string path, List<DraftDecision> decisions, List<string> errors)
    {
        string text = NodeBuilder.NormalizeText(note.Text);
        var op = new JsonObject { ["op"] = "createOrUpdateNote", ["record"] = note.Record, ["text"] = text };

        int index;
        if (note.Replace is not null)
        {
            if (sequence.FindHeld(note.Replace, out string? problem) is not { } replaced)
            {
                errors.Add($"{path}.replace: {problem}.");
                return null;
            }
            if (sequence.IndexOf(text) is var same && same >= 0 && same != replaced)
            {
                errors.Add($"{path}.text is the text of another note on {note.Record}, \"{NoteSequence.Opening(text)}\"; withdraw this one instead.");
                return null;
            }
            string old = sequence.TextAt(replaced);
            op["note"] = old;
            op["replacedCitations"] = "drop";
            op["deleteUncitedSources"] = true;
            sequence.Rewrite(replaced, text);
            decisions.Add(new DraftDecision(DraftDecisionKinds.Resolved,
                $"replaced: the note \"{NoteSequence.Opening(old)}\" on {note.Record}, with its citations", [.. FindingsOf(note)]));
            index = replaced;
        }
        else index = sequence.Write(text);

        int correcting = note.Cites.ToList().FindIndex(c => c.ReplacesPage is not null);
        if (correcting >= 0 && !sequence.IsHeld(index))
        {
            errors.Add($"{path}.cites[{correcting}].replacesPage corrects a citation of a held note, but {note.Record} holds no note " +
                       $"with this text, \"{NoteSequence.Opening(text)}\"; give the held note's full text as text.");
            return null;
        }

        if (note.After is not null && !Place(note, sequence, index, op, $"{path}.after", errors)) return null;

        op["purpose"] = CreateOrUpdateNoteOp.BiographyPurpose;
        var claims = note.Cites.Select(citations.NoteClaim).ToList();
        AttachCitations(op, CitationBuilder.Build(claims).WithCommentary(note.Cites.Zip(claims, (cite, claim) => (claim.Cite, cite.Commentary))));
        return Backed(op, FindingsOf(note));
    }

    static bool Place(DraftNote note, NoteSequence sequence, int index, JsonObject op, string path, List<string> errors)
    {
        if (sequence.FindAny(note.After!, out string? problem) is not { } anchor)
        {
            errors.Add($"{path}: {problem}.");
            return false;
        }
        if (anchor == index)
        {
            errors.Add($"{path} names the note itself.");
            return false;
        }
        op["after"] = sequence.PlaceAfter(index, anchor);
        return true;
    }

    static IEnumerable<string> FindingsOf(DraftNote note) => note.Cites.Select(c => c.Finding!).Distinct(StringComparer.Ordinal);
}
