using System.Text.RegularExpressions;

namespace GedCore.Apply;

/// <summary>
/// Node-construction and structure-editing helpers shared by the op classes.
/// File conventions live here: zero-padded days, event detail (DATE/PLAC)
/// ahead of citations/links/notes, vitals inserted before FAMS/FAMC/NOTE/UID,
/// citation sub-order PAGE → DATA → QUAY → NOTE.
/// </summary>
internal static class NodeBuilder
{
    private static readonly Regex UnpaddedDay = new(@"^(\d) ([A-Z]{3} \d{4})$", RegexOptions.Compiled);

    public static GedRecord NewNode(int level, string tag, string value) =>
        new(level, null, tag, value);

    public static GedRecord NoteNode(int level, string text, string? mime = null)
    {
        var note = NewNode(level, "NOTE", "");
        SetNoteText(note, text);
        SetNoteMime(note, mime);
        return note;
    }

    /// <summary>Write multi-line note text as a NOTE payload followed by CONT children.</summary>
    public static void SetNoteText(GedRecord note, string text)
    {
        string[] lines = NormalizeText(text).Split('\n');
        note.SetValue(GedRecord.EscapeAtSign(lines[0]));
        note.Children.RemoveAll(child => child.Tag is "CONT" or "CONC" or "_CONC");
        for (int index = 1; index < lines.Length; index++)
            Attach(note, NewNode(note.Level + 1, "CONT", lines[index]), at: index - 1);
    }

    public static string NormalizeText(string text) =>
        text.Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>
    /// Set the GEDCOM 7 MIME type for a NOTE. Plain text is represented by no
    /// MIME child, preserving the conventional compact form.
    /// </summary>
    public static bool SetNoteMime(GedRecord note, string? mime)
    {
        var existing = note.FirstChild("MIME");
        if (mime is null)
        {
            if (existing is null) return false;
            note.Children.Remove(existing);
            return true;
        }

        if (existing is not null)
        {
            if (existing.Value == mime) return false;
            existing.SetValue(mime);
            return true;
        }

        int at = note.Children.FindLastIndex(child => child.Tag is "CONT" or "CONC" or "_CONC") + 1;
        Attach(note, NewNode(note.Level + 1, "MIME", mime), at);
        return true;
    }

    public static void Attach(GedRecord parent, GedRecord child, int? at = null)
    {
        child.Parent = parent;
        if (at is int i) parent.Children.Insert(i, child);
        else parent.Children.Add(child);
    }

    /// <summary>'2 JUN 1949' → '02 JUN 1949', matching the file's zero-padded style.</summary>
    public static string PadDay(string date)
    {
        var m = UnpaddedDay.Match(date);
        return m.Success ? $"0{m.Groups[1].Value} {m.Groups[2].Value}" : date;
    }

    public static GedRecord EventNode(int level, string tag, EventValue? value,
                                      IReadOnlyList<Citation> citations,
                                      IReadOnlyList<SubStructure>? substructures = null)
    {
        var node = NewNode(level, tag, GedRecord.EscapeAtSign(value?.Text ?? ""));
        if (value?.Date is not null) Attach(node, NewNode(level + 1, "DATE", PadDay(value.Date)));
        if (value?.Place is not null) Attach(node, NewNode(level + 1, "PLAC", value.Place));
        foreach (var (sub, i) in (substructures ?? []).Where(s => s.Value.Length > 0).Select((s, i) => (s, i)))
            Attach(node, NewNode(level + 1, sub.Tag, sub.Value), at: i);
        foreach (var cit in citations)
            Attach(node, CitationNode(level + 1, cit));
        return node;
    }

    public static GedRecord CitationNode(int level, Citation cit)
    {
        if (cit.Remove.Count > 0)
            throw new InvalidOperationException($"citation {cit.Source}: \"remove\" names no held citation; a new citation has nothing to remove");

        var sour = NewNode(level, "SOUR", cit.Source);
        if (cit.Page is not null) Attach(sour, NewNode(level + 1, "PAGE", cit.Page));
        if (cit.DataText is not null)
        {
            var data = NewNode(level + 1, "DATA", "");
            Attach(data, NewNode(level + 2, "TEXT", GedRecord.EscapeAtSign(cit.DataText)));
            Attach(sour, data);
        }
        if (cit.Quay is not null) Attach(sour, NewNode(level + 1, "QUAY", cit.Quay.Value.ToString()));
        if (cit.LinkXref is not null) Attach(sour, NewNode(level + 1, "OBJE", cit.LinkXref));
        if (cit.Commentary is not null) Attach(sour, NoteNode(level + 1, cit.Commentary));
        return sour;
    }

    /// <summary>
    /// Insert after the last existing record of <paramref name="tag"/>, keeping
    /// same-type records grouped. When the file carries none yet (e.g. the
    /// first-ever <c>OBJE</c>), falls back to just before <c>TRLR</c> — the same
    /// fallback <c>Ged70Upgrader</c> uses when it introduces the file's first
    /// free-text-derived <c>SOUR</c> record.
    /// </summary>
    public static void InsertAfterLastOfKind(GedDocument doc, string tag, GedRecord rec)
    {
        int last = -1;
        for (int i = 0; i < doc.Records.Count; i++)
            if (doc.Records[i].Tag == tag) last = i;
        int insertAt = last < 0 ? doc.MutableRecords.Count - 1 : last + 1;
        doc.MutableRecords.Insert(insertAt, rec);
    }

    /// <summary>
    /// Insert an event-detail node (DATE/PLAC) ahead of any citation/link/note,
    /// so event detail stays before SOUR/OBJE/NOTE as the file convention expects.
    /// </summary>
    public static void InsertEventDetail(GedRecord fact, GedRecord node)
    {
        int anchor = fact.Children.FindIndex(c => c.Tag is "SOUR" or "OBJE" or "NOTE" or "SNOTE");
        Attach(fact, node, at: anchor < 0 ? null : anchor);
    }

    /// <summary>
    /// Insert a new vital fact on a record, ahead of links/notes/UID so events
    /// stay grouped, matching the file's layout.
    /// </summary>
    public static void InsertFact(GedRecord record, GedRecord fact)
    {
        int anchor = record.Children.FindIndex(
            c => c.Tag is "FAMS" or "FAMC" or "NOTE" or "SNOTE" or "UID");
        Attach(record, fact, at: anchor < 0 ? null : anchor);
    }

    /// <summary>
    /// Rebuild a subtree at a new level (GedRecord.Level is fixed at
    /// construction), used to move a citation from a fact to a NOTE.
    /// </summary>
    public static GedRecord Relevel(GedRecord node, int level)
    {
        var copy = NewNode(level, node.Tag, node.Value);
        foreach (var child in node.Children)
            Attach(copy, Relevel(child, level + 1));
        return copy;
    }

    /// <summary>
    /// Attach a new citation to a structure (a fact node, or a FAM record for
    /// relationship provenance), returning the log fragment.
    /// </summary>
    public static string AddCitation(ApplyState state, GedRecord structure, Citation cit)
    {
        // record-level provenance (FAM) sits before trailing NOTE/UID;
        // fact-level citations go last within the fact
        int? at = null;
        if (structure.Xref is not null)
        {
            int anchor = structure.Children.FindIndex(c => c.Tag is "NOTE" or "SNOTE" or "UID");
            if (anchor >= 0) at = anchor;
        }
        var node = CitationNode(structure.Level + 1, cit);
        RecordCitationFields(state, node, cit);
        Attach(structure, node, at);
        state.Mutated();
        state.Touch(structure);
        return DescribeCitation(cit);
    }

    public static string DescribeCitation(Citation cit) =>
        cit.IsCommentaryOnly ? "added commentary" : cit.Page is null ? $"cited {cit.Source}" : $"cited {cit.Source} ({cit.Page})";

    /// <summary>
    /// Update one existing citation node in place: every requested field
    /// equal → no-op (returns null); a differing field → rewritten, returning
    /// a log fragment naming what changed. Fields the request omits are left
    /// alone.
    /// </summary>
    public static string? UpdateCitation(ApplyState state, GedRecord structure, GedRecord existing, Citation cit)
    {
        RecordCitationFields(state, existing, cit);
        var changes = new List<string>();
        if (existing.Value != cit.Source)
        {
            changes.Add($"source {existing.Value} → {cit.Source}");
            existing.SetValue(cit.Source);
        }
        if (cit.Page is not null && !cit.Remove.Contains("page"))
            UpsertSub(existing, "PAGE", cit.Page, at: 0, changes);
        if (cit.DataText is not null)
        {
            var data = existing.FirstChild("DATA");
            if (data is null)
            {
                data = NewNode(existing.Level + 1, "DATA", "");
                int at = existing.FirstChild("PAGE") is null ? 0 : 1;
                Attach(existing, data, at);
            }
            UpsertSub(data, "TEXT", GedRecord.EscapeAtSign(cit.DataText), at: 0, changes);
        }
        if (cit.Quay is not null && !cit.Remove.Contains("quay"))
            UpsertSub(existing, "QUAY", cit.Quay.Value.ToString(), at: null, changes);
        if (cit.Commentary is not null)
            UpsertCommentary(existing, cit.Commentary, changes);
        if (cit.Url is not null && CitationLinks.Relink(state.Doc, existing, cit.LinkXref))
            changes.Add(cit.Url.Length > 0 ? $"linked {cit.Url}" : "web link removed");
        if (cit.Url is { Length: > 0 } url && state.RetitledLinks.Remove(url, out var retitled))
            changes.Add(retitled);
        RemoveCitationFields(existing, cit.Remove, changes);

        if (changes.Count == 0) return null;
        state.Mutated();
        state.Touch(structure);
        return $"updated citation {cit.Source} ({string.Join("; ", changes)})";
    }

    private static void RemoveCitationFields(GedRecord citation, IReadOnlyList<string> fields, List<string> changes)
    {
        foreach (var field in fields)
        {
            string tag = field switch { "page" => "PAGE", "quay" => "QUAY", _ => "NOTE" };
            if (citation.FirstChild(tag) is not { } held) continue;
            citation.Children.Remove(held);
            changes.Add($"{field} '{held.FullValue()}' removed");
        }
    }

    // A citation carries one commentary NOTE; a new commentary replaces its text.
    private static void UpsertCommentary(GedRecord citation, string commentary, List<string> changes)
    {
        string text = NormalizeText(commentary);
        var note = citation.FirstChild("NOTE");
        if (note is null)
        {
            Attach(citation, NoteNode(citation.Level + 1, commentary));
            changes.Add("commentary added");
        }
        else if (note.FullValue() != text)
        {
            SetNoteText(note, commentary);
            changes.Add("commentary replaced");
        }
    }

    /// <summary>
    /// Register this citation's field writes with the run so a second op that
    /// would overwrite an earlier op's differing value on the same citation
    /// node fails the run cleanly instead of silently discarding it.
    /// </summary>
    private static void RecordCitationFields(ApplyState state, GedRecord citation, Citation cit)
    {
        if (cit.Page is not null && !cit.Remove.Contains("page")) state.RecordCitationField(citation, cit.Source, "PAGE", cit.Page);
        if (cit.DataText is not null) state.RecordCitationField(citation, cit.Source, "DATA.TEXT", cit.DataText);
        if (cit.Quay is not null && !cit.Remove.Contains("quay"))
            state.RecordCitationField(citation, cit.Source, "QUAY", cit.Quay.Value.ToString());
        if (cit.Commentary is not null) state.RecordCitationField(citation, cit.Source, "NOTE", cit.Commentary);
        if (cit.Url is not null) state.RecordCitationField(citation, cit.Source, "OBJE", cit.Url);
    }

    private static void UpsertSub(GedRecord parent, string tag, string value,
                                  int? at, List<string> changes)
    {
        var sub = parent.FirstChild(tag);
        if (sub is null)
        {
            Attach(parent, NewNode(parent.Level + 1, tag, value), at);
            changes.Add($"{tag} added '{value}'");
        }
        else if (sub.Value != value)
        {
            changes.Add($"{tag} '{sub.Value}' → '{value}'");
            sub.SetValue(value);
        }
    }

    /// <summary>
    /// Disposition of citation(s) attached to a fact whose value is being
    /// replaced or deleted: "keep" leaves them in place (only meaningful for
    /// updates); "drop" removes them, since a corrected value and the citations
    /// that supported it have no place in the record.
    /// Returns a log fragment naming what became of each existing citation, or null when there were none.
    /// </summary>
    public static string? DisposeCitations(ApplyState state, GedRecord record, GedRecord factNode, string mode)
    {
        var citations = factNode.ChildrenByTag("SOUR").ToList();
        if (citations.Count == 0) return null;

        string fate = mode == "drop" ? "dropped" : "kept";
        string disposition = $"replacedCitations={mode}: " +
            string.Join(", ", citations.Select(c => $"{fate} {DescribeExisting(c)}"));
        if (mode == "keep") return disposition;

        foreach (var cit in citations)
            factNode.Children.Remove(cit);
        state.Mutated();
        state.Touch(record);
        return disposition;
    }

    static string DescribeExisting(GedRecord citation) =>
        citation.FirstChild("PAGE")?.Value is { Length: > 0 } page ? $"{citation.Value} ({page})" : citation.Value;
}

/// <summary>Validation helpers shared by the op classes.</summary>
internal static class OpChecks
{
    /// <summary>
    /// Reject the reserved <see cref="GedRecord.VoidPointer"/> wherever an op
    /// field names a record it expects to target (as opposed to create).
    /// Returns true (having appended the error) when <paramref name="xref"/>
    /// is <c>@VOID@</c>, so the caller can short-circuit its own not-found
    /// check with one consistent message.
    /// </summary>
    public static bool RejectVoid(string context, string xref, List<string> errors)
    {
        if (xref != GedRecord.VoidPointer) return false;
        errors.Add($"{context}: {GedRecord.VoidPointer} is not an addressable record");
        return true;
    }

    /// <summary>
    /// The generic fact ops write and remove facts of people and families only; anything else there is a link or an
    /// attachment whose other half they would leave behind.
    /// </summary>
    public static bool RejectNonFact(ResolutionContext ctx, string context, string record, string fact, List<string> errors)
    {
        int before = errors.Count;
        RejectNonFactTag(context, fact, errors);
        if (!ctx.HoldsFacts(record))
            errors.Add($"{context}: {record} is not a person or family; facts are written on those records only");
        return errors.Count > before;
    }

    public static void RejectNonFactTag(string context, string tag, List<string> errors)
    {
        if (!CreateOrUpdateVitalOp.IsFactTag(tag))
            errors.Add($"{context}: {tag} is not a fact tag; change family links with the spouse, child and parent ops, " +
                       "and citations, notes and media with their own ops");
    }

    /// <summary>A family event may not be written or cited on a person; deleting one stays allowed.</summary>
    public static void RejectFamilyEventOnPerson(ResolutionContext ctx, string context, string record, string? fact,
                                                 List<string> errors)
    {
        if (FamilyEvents.Contains(fact) && ctx.IsPerson(record))
            errors.Add($"{context}: {fact} is a family event and {record} is a person; " +
                       "record it on the couple's family (FAM) instead");
    }

    public static void CitationsValid(ResolutionContext ctx, string context,
                                      IReadOnlyList<Citation> citations, List<string> errors)
    {
        foreach (var cit in citations)
        {
            if (cit.IsCommentaryOnly)
                CommentaryOnlyValid(context, cit, errors);
            else if (!ctx.Known(cit.Source))
                errors.Add($"{context}: citation source {cit.Source} unknown");
            // A citation value carrying a raw line break serializes to an
            // unparseable line (the tool does not split PAGE/TEXT into CONT
            // continuation lines); reject it here so it fails at validation
            // with a clear message rather than in the reparse-verify step.
            ProseXrefGuard.Check(context, $"citation {cit.Source} page", cit.Page, errors);
            ProseXrefGuard.Check(context, $"citation {cit.Source} dataText", cit.DataText, errors);
            ProseXrefGuard.Check(context, $"citation {cit.Source} commentary", cit.Commentary, errors);
            if (cit.Commentary is not null && cit.Commentary.Trim().Length == 0)
                errors.Add($"{context}: citation {cit.Source} commentary is blank; omit it instead");
            if (HasLineBreak(cit.Page))
                errors.Add($"{context}: citation {cit.Source} page contains a line break — " +
                           "citation values must be single-line");
            if (HasLineBreak(cit.DataText))
                errors.Add($"{context}: citation {cit.Source} dataText contains a line break — " +
                           "flatten it to a single line (join phrases with '. ')");
            // Naming the same page as replaced comments on the held citation, and is refused when none holds it.
            if (cit.ReplacesPage is not null && ((cit.Page ?? "") == cit.ReplacesPage ? cit.Commentary is null : cit.Page is null))
                errors.Add($"{context}: citation {cit.Source} replacesPage names the page to correct, so it needs a different \"page\"");
            LinkValid(context, cit, errors);
            if (cit.Remove.Contains("commentary") && cit.Commentary is not null)
                errors.Add($"{context}: citation {cit.Source} gives commentary and removes it; do one");
        }
        foreach (var dup in citations.Where(c => !c.IsCommentaryOnly).GroupBy(c => (c.Source, Page: c.Page ?? "", c.Quay)).Where(g => g.Count() > 1))
            errors.Add($"{context}: source {dup.Key.Source} cited twice on one structure" +
                       (dup.Key.Page.Length > 0 ? $" with the same page ({dup.Key.Page})" : " with no page") +
                       (dup.Key.Quay is { } quay ? $" and grade (QUAY {quay})" : ""));
        foreach (var dup in citations.Where(c => c.IsCommentaryOnly && c.Commentary is not null)
                     .GroupBy(c => NodeBuilder.NormalizeText(c.Commentary!)).Where(g => g.Count() > 1))
            errors.Add($"{context}: the same commentary is given twice on one structure");
    }

    private static void LinkValid(string context, Citation cit, List<string> errors)
    {
        if (cit.Url is { Length: > 0 } && (!WebAddress.Is(cit.Url) || cit.Url.Any(char.IsWhiteSpace)))
            errors.Add($"{context}: citation {cit.Source} url must be an http or https address with no spaces");
        if (cit.UrlTitle is not null && string.IsNullOrEmpty(cit.Url))
            errors.Add($"{context}: citation {cit.Source} urlTitle titles the url; give the url too");
        ProseXrefGuard.Check(context, $"citation {cit.Source} urlTitle", cit.UrlTitle, errors);
        if (HasLineBreak(cit.UrlTitle))
            errors.Add($"{context}: citation {cit.Source} urlTitle contains a line break");
    }

    // A citation of no source holds only the author's commentary: there is no page, extract or grade to give.
    private static void CommentaryOnlyValid(string context, Citation cit, List<string> errors)
    {
        if (cit.Commentary is null)
            errors.Add($"{context}: a {GedRecord.VoidPointer} citation cites no source, so it needs \"commentary\"");
        if (cit.Page is not null || cit.DataText is not null || cit.Quay is not null || cit.ReplacesPage is not null || cit.Url is not null || cit.Remove.Count > 0)
            errors.Add($"{context}: a {GedRecord.VoidPointer} citation holds only commentary; page, replacesPage, dataText and quay belong to a cited source");
    }

    private static bool HasLineBreak(string? value) =>
        value is not null && (value.Contains('\n') || value.Contains('\r'));


    /// <summary>Validates citations supplied on facts carried inline by a new-person description.</summary>
    public static void InlineFactsValid(ResolutionContext ctx, string context,
                                        PersonRef person, List<string> errors)
    {
        foreach (var fact in person.Facts)
        {
            RejectNonFactTag($"{context}: inline fact on {person.Xref}", fact.Fact, errors);
            CitationsValid(ctx, $"{context}: inline {fact.Fact} on {person.Xref}", fact.Citations, errors);
        }
    }

    /// <summary>
    /// Validates a "notDuplicateOf" override: each entry must name one
    /// specific, already-known real person -- never blank and never
    /// @VOID@ -- so the field can't be used as a blanket bypass.
    /// </summary>
    public static void NotDuplicateOfValid(ResolutionContext ctx, string context,
                                           IReadOnlyList<string> notDuplicateOf, List<string> errors)
    {
        foreach (var xref in notDuplicateOf)
        {
            if (string.IsNullOrWhiteSpace(xref))
                errors.Add($"{context}: notDuplicateOf entries must name a specific person xref");
            else if (RejectVoid($"{context}: notDuplicateOf", xref, errors)) { }
            else if (!ctx.Known(xref))
                errors.Add($"{context}: notDuplicateOf {xref} unknown");
        }
    }
}
