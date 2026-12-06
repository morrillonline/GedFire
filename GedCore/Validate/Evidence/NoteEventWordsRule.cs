namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN593 (policy noteEventWords): a note that speaks of an event, in the words the policy gives for its tag, on a record
/// that does not hold that event.
/// </summary>
internal sealed class NoteEventWordsRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var note in context.Notes)
            foreach (var (tag, words) in context.Options.NoteEventWords)
                if (words.Match(note.Op.Text) is { Success: true } said && context.Record(note.Record) is { } record && record.FirstChild(tag) is null)
                    report.Warn("GEN593", $"{EvidenceValues.ItemLabel(note.Item)}: {note.Record} note speaks of {tag} (\"{said.Value}\"), " +
                        $"but the record holds no {tag}; write the fact with its citation, or leave the event out of the note.", note.Record, "NOTE");
    }
}
