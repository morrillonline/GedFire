using GedCore.Apply;

namespace GedCore.Import;

/// <summary>
/// Merges a source person or family into the master record it was matched to, adding only what the master lacks: a
/// fact, a citation, a note, a media link, or another structure. A source fact that differs from the master's value of
/// the same fact is a conflict: the master's value stays, nothing is written, and the report names both. Citations
/// are copied as the source holds them, page and grade included, and never graded up.
/// </summary>
internal sealed class RecordMerger(MergeContext context, ImportResolver resolver)
{
    // Relationships are merged with families; the source's change date and identifiers are its own.
    static readonly HashSet<string> Structural = new(StringComparer.Ordinal) { "CHAN", "UID", "FAMC", "FAMS", "HUSB", "WIFE", "CHIL", "RIN" };
    static readonly HashSet<string> FactTags = new(CreateOrUpdateVitalOp.Facts, StringComparer.Ordinal);
    static readonly HashSet<string> Singular = new(StringComparer.Ordinal) { "RESN" };

    static readonly string[] BeforeFacts = ["FAMS", "FAMC", "SOUR", "OBJE", "NOTE", "SNOTE", "UID", "CHAN"];
    static readonly string[] BeforeCitations = ["NOTE", "SNOTE", "UID", "CHAN"];
    static readonly string[] BeforeTrailing = ["UID", "CHAN"];

    ImportReport Report => context.Report;

    public void Merge(GedRecord target, GedRecord source)
    {
        foreach (var child in source.Children.Where(c => !Structural.Contains(c.Tag)))
        {
            if (FactTags.Contains(child.Tag)) MergeFact(target, source, child);
            else MergeRecordDetail(target, source, child);
        }
    }

    void MergeFact(GedRecord target, GedRecord sourceRecord, GedRecord fact)
    {
        var held = target.ChildrenByTag(fact.Tag).ToList();
        if (held.FirstOrDefault(h => FactAgreement.Agree(h, fact)) is { } same)
        {
            foreach (var detail in fact.Children.Where(c => c.Tag is "SOUR" or "NOTE" or "SNOTE" or "OBJE"))
                MergeDetail(same, detail, at: null);
            return;
        }

        var rival = CreateOrUpdateVitalOp.IsSingleValued(fact.Tag)
            ? held.FirstOrDefault()
            : held.FirstOrDefault(h => FactAgreement.SameDate(h, fact));
        if (rival is not null)
        {
            Report.Conflicts.Add(new ImportConflict(target.Xref!, sourceRecord.Xref!, fact.Tag,
                Side(rival, context.MasterRecord), Side(fact, context.SourceRecord)));
            return;
        }

        if (Add(target, fact, fact.Tag == "NAME" ? null : BeforeFacts, fact.Tag == "NAME")) Report.FactsAdded++;
    }

    void MergeRecordDetail(GedRecord target, GedRecord sourceRecord, GedRecord child)
    {
        if (child.Tag is "SOUR" or "NOTE" or "SNOTE" or "OBJE")
        {
            MergeDetail(target, child, child.Tag is "NOTE" or "SNOTE" ? BeforeTrailing : BeforeCitations);
            return;
        }
        if (target.Children.Any(c => resolver.SameStructure(c, child))) return;
        if (Singular.Contains(child.Tag) && target.FirstChild(child.Tag) is { } held)
        {
            Report.Conflicts.Add(new ImportConflict(target.Xref!, sourceRecord.Xref!, child.Tag,
                new FactSide(held.FullValue(), []), new FactSide(child.FullValue(), [])));
            return;
        }
        if (Add(target, child, BeforeTrailing)) Report.FactsAdded++;
    }

    // A citation, note or media link, on a record or within a fact, added when the target lacks it.
    void MergeDetail(GedRecord target, GedRecord detail, string[]? at)
    {
        switch (detail.Tag)
        {
            case "SOUR" when !HasCitation(target, detail):
                if (Add(target, detail, at)) Report.CitationsAdded++;
                break;
            case "NOTE" or "SNOTE" when !HasNote(target, detail):
                if (Add(target, detail, at)) Report.NotesAdded++;
                break;
            case "OBJE" when !HasMediaLink(target, detail):
                if (Add(target, detail, at)) Report.MediaLinksAdded++;
                break;
        }
    }

    bool HasCitation(GedRecord target, GedRecord citation)
    {
        var held = target.ChildrenByTag("SOUR").ToList();
        if (citation.IsVoidPointer)
            return held.Any(c => c.IsVoidPointer && NoteText.Fold(Commentary(c)) == NoteText.Fold(Commentary(citation)));
        string? source = resolver.Find(citation.Value);
        return source is not null && held.Any(c => c.Value == source && Page(c) == Page(citation));
    }

    bool HasNote(GedRecord target, GedRecord note)
    {
        string folded = NoteText.Fold(Text(note, context.SourceRecord));
        return target.Children.Where(c => c.Tag is "NOTE" or "SNOTE").Any(n => NoteText.Fold(Text(n, context.MasterRecord)) == folded);
    }

    bool HasMediaLink(GedRecord target, GedRecord link) =>
        resolver.Find(link.Value) is { } media && target.ChildrenByTag("OBJE").Any(o => o.Value == media);

    // Inserted before the first of the tags that follow it, or at the end; a name goes after the names held.
    bool Add(GedRecord target, GedRecord node, string[]? before, bool afterNames = false)
    {
        if (resolver.Copy(node, target.Level + 1) is not { } copy) return false;
        int at = afterNames
            ? target.Children.FindLastIndex(c => c.Tag == "NAME") + 1
            : before is null ? -1 : target.Children.FindIndex(c => before.Contains(c.Tag));
        NodeBuilder.Attach(target, copy, at < 0 ? null : at);
        context.Mutated();
        return true;
    }

    static string Text(GedRecord note, Func<string, GedRecord?> records) =>
        note.Tag == "SNOTE" ? records(note.Value)?.FullValue() ?? "" : note.FullValue();

    static string Commentary(GedRecord citation) => citation.FirstChild("NOTE")?.FullValue() ?? "";

    static string Page(GedRecord citation) =>
        string.Join(' ', (citation.FirstChild("PAGE")?.FullValue() ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    static FactSide Side(GedRecord fact, Func<string, GedRecord?> records) => new(
        FactAgreement.Describe(fact),
        [.. fact.ChildrenByTag("SOUR").Select(c => Cited(c, records))]);

    static string Cited(GedRecord citation, Func<string, GedRecord?> records)
    {
        if (citation.IsVoidPointer) return "commentary only";
        string title = records(citation.Value)?.FirstChild("TITL")?.FullValue() is { Length: > 0 } t ? t : citation.Value;
        return Page(citation) is { Length: > 0 } page ? $"{title} ({page})" : title;
    }
}
