using System.Globalization;
using System.Text.RegularExpressions;
using GedCore.Ged70;
using GedCore.Validate;

namespace GedCore.Apply;

/// <summary>
/// Applies an approved proposal changeset (dialect v2, see
/// <see cref="ChangeOp"/>) to a GEDCOM 7 master file.
///
/// Safety model:
///   1. every op validates against the parsed document before anything is
///      modified — target xrefs resolve, fact selectors are unambiguous,
///      cited sources resolve, provenance requirements hold; ops that will
///      create records register their xrefs so later ops validate against
///      the planned state;
///   2. application happens on the in-memory tree; every replacement is
///      logged with the value it replaced, every no-op with why — the
///      dry-run log is the review artifact for the unconditional-update
///      semantics;
///   3. a run whose ops were all no-ops leaves the file untouched (re-runs
///      are byte-identical by construction);
///   4. otherwise the result is serialized and verified in memory (parse →
///      re-serialize byte-stable, pointer resolution, signed record-count
///      deltas, no newly created source left uncited) and the file on disk is
///      only replaced after every check passes, in one step from a verified
///      temporary copy — there is no window where a bad state exists on disk;
///   5. a newSources[] entry is only created when some selected item actually
///      cites it (or nothing in the whole changeset cites it, i.e. it's
///      prepared ahead of citing it) — excluding an item via --items also
///      excludes the sources that item alone needed, rather than leaving them
///      as uncited orphans.
///
/// File conventions are preserved by construction: Ged70Formatter emits
/// UTF-8 BOM + CRLF; new records go at the end of their record-type block;
/// FAMS is inserted before FAMC; days of month are zero-padded to match the
/// file's style; new INDI/FAM records carry a UID.
/// </summary>
public static class ChangesetApplier
{
    private static readonly Regex PointerPayload = new(@"^@[A-Za-z0-9_]+@$", RegexOptions.Compiled);

    /// <summary>
    /// Apply a changeset to a file on disk. A mutating run holds the file's
    /// write lock (see <see cref="LockedGedcomFile"/>) from the initial read
    /// through the replacement, so concurrent writers run one at a time and
    /// each applies to what the one before it wrote; a writer that cannot
    /// get the lock, or cannot replace the file, throws IOException with the
    /// file untouched -- callers should treat that as a normal apply
    /// failure, not let it propagate unhandled. A dry run takes no lock and
    /// holds the file only for as long as it takes to read it, so it is
    /// never held up by a writer and barely holds one up.
    /// </summary>
    public static ApplyResult Run(string gedcomPath, Changeset changeset,
                                  IReadOnlyCollection<int> itemNumbers, bool dryRun, DateTime? utcNow = null,
                                  CancellationToken cancellationToken = default)
    {
        if (dryRun)
            return Run(GedReader.ReadAllBytes(gedcomPath), changeset, itemNumbers, dryRun: true, utcNow, cancellationToken);

        using var file = LockedGedcomFile.Open(gedcomPath, cancellationToken);
        var result = Run(file.ReadAllBytes(), changeset, itemNumbers, dryRun: false, utcNow, cancellationToken);
        if (result.Success && result.OutputBytes is not null) file.Replace(result.OutputBytes);
        return result;
    }

    /// <summary>
    /// Apply a changeset wholly in memory. A successful mutating application
    /// supplies verified replacement bytes through <see cref="ApplyResult.OutputBytes"/>.
    /// <paramref name="cancellationToken"/> is checked between phases and
    /// inside the op-apply loops and the two checkers' own per-record loops
    /// -- see those methods -- so a cancelled MCP request actually stops
    /// work here instead of running to completion regardless (the write
    /// lock above is released cleanly either way, since the resulting
    /// OperationCanceledException unwinds through its `using`).
    /// </summary>
    public static ApplyResult Run(byte[] originalBytes, Changeset changeset,
                                  IReadOnlyCollection<int> itemNumbers, bool dryRun, DateTime? utcNow = null,
                                  CancellationToken cancellationToken = default)
    {
        var result = new ApplyResult();
        var doc = Ged70Parser.Read(new MemoryStream(originalBytes));
        var beforeCounts = CountRecords(doc);
        // beforeDiags is computed later, once the touched-person scope is known
        // (see the post-apply gate below) -- GEN301 duplicate detection is too
        // expensive to run unscoped on every call against a large document.

        var known = changeset.Items.Select(i => i.Number).ToHashSet();
        var unknown = itemNumbers.Where(n => !known.Contains(n)).ToList();
        if (unknown.Count > 0)
        {
            result.Errors.Add($"item(s) not in changeset: {string.Join(", ", unknown)}");
            return result;
        }

        var selectedItems = changeset.Items.Where(i => itemNumbers.Contains(i.Number)).ToList();

        // A newSources[] group is cited by an item when one of that item's ops names
        // its xref in a citation (see ChangeOp.CitedSources). A group nothing in the
        // WHOLE changeset cites is a source prepared ahead of citing it and stays
        // always-applied; a group some item does cite is only applied when a selected
        // item is among its citers — otherwise it would land in the file uncited, an
        // orphan `SOUR` record `--items` was supposed to have excluded entirely.
        var citedByAnyItem = changeset.Items
            .SelectMany(i => i.Ops.SelectMany(op => op.CitedSources))
            .ToHashSet(StringComparer.Ordinal);
        var citedBySelectedItems = selectedItems
            .SelectMany(i => i.Ops.SelectMany(op => op.CitedSources))
            .ToHashSet(StringComparer.Ordinal);
        var usedSources = changeset.NewSources
            .Where(g => !citedByAnyItem.Contains(g.Xref) || citedBySelectedItems.Contains(g.Xref))
            .ToList();
        foreach (var skipped in changeset.NewSources.Except(usedSources))
            result.Log.Add($"newSources {skipped.Xref}: skipped (cited only by excluded item(s))");

        var selectedOps = usedSources.SelectMany(g => g.Ops)
            .Concat(selectedItems.SelectMany(i => i.Ops))
            .ToList();
        result.QuotationStrip = QuotationStrip.Of(selectedOps);
        result.PageStrip = PageStrip.Of(selectedOps);

        var ctx = new ResolutionContext(doc);
        foreach (var op in selectedOps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            op.Validate(ctx, result.Errors);
            if (result.Errors.Count == 0
                && op is CreateOrUpdateVitalOp { Fact: "SEX", Mode: "upsert", Value.Text: { } sex } vital)
                ctx.PlannedSex[vital.Record] = sex;
        }
        foreach (var item in selectedItems)
            SharedSourceCopier.ValidateItem(doc, item, result.Errors);
        result.Errors.AddRange(usedSources.SelectMany(g => g.TextErrors).Concat(selectedItems.SelectMany(i => i.TextErrors)));
        if (result.Errors.Count > 0) return result;

        // New-person duplicate detection runs after every op's own Validate,
        // once ResolutionContext.Placeholders is fully populated and every
        // selected op is available to gather evidence from — a per-op check
        // couldn't see operations after the creating PersonRef.
        PersonDuplicateDetector.Check(doc, ctx, selectedOps, result.Errors, result.Log);
        result.Errors.AddRange(RelativeDuplicateCheck.Check(selectedOps, new DocumentRelatives(doc)));
        if (result.Errors.Count > 0) return result;

        result.Log.Add($"validation OK ({selectedOps.Count} ops, items {string.Join(",", itemNumbers.OrderBy(n => n))})");

        // Dry-run runs the same in-memory Apply sequence as the real path but skips
        // StampChangeDates, serialization, and OutputBytes, so validate_changeset sees the
        // same "after" state apply_changeset does. The mutation is on doc and is discarded.
        var state = utcNow is { } fixedClock ? new ApplyState(doc) { UtcNow = fixedClock } : new ApplyState(doc);
        try
        {
            foreach (var op in usedSources.SelectMany(g => g.Ops))
            {
                cancellationToken.ThrowIfCancellationRequested();
                op.Apply(state, result.Log);
            }
            foreach (var item in selectedItems)
            {
                state.BeginItem(item.Number);
                int mutationsBefore = state.Mutations;
                SharedSourceCopier.PrepareItem(state, item, result.Log);
                foreach (var op in item.Ops)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    state.CurrentOp = op;
                    op.Apply(state, result.Log);
                }
                state.CurrentOp = null;
                if (state.Mutations == mutationsBefore) state.Journal.UnchangedItems.Add(item.Number);
                result.Log.Add($"item {item.Number}: applied ({item.Target})");
            }
            ApplyFamsBackLinks(state, result.Log);
            ApplyFamcBackLinks(state, result.Log);
            SharedNotes.DeleteUnused(state, result.Log);
            UncitedSources.Delete(state, result.Log);
        }
        catch (InvalidOperationException ex)
        {
            // An op's own assumptions about the document state were violated at
            // apply time (e.g. Validate and Apply resolved a target differently) —
            // report it through the normal failure path rather than an unhandled
            // exception. Nothing has been written yet, so the file is untouched.
            result.Errors.Add($"apply-time invariant violated: {ex.Message}");
            return result;
        }

        result.Journal = state.Journal;
        state.Journal.Minted = state.MintedXrefs;
        result.Applied = doc;

        if (state.Mutations == 0)
        {
            result.MintedXrefs = state.MintedXrefs;
            result.CopiedSources = state.CopiedSources;
            result.Log.Add("no changes; file untouched");
            result.Success = true;
            return result;
        }

        if (!dryRun) StampChangeDates(state, result.Log);

        if (!PostApplyGatePasses(originalBytes, state, result, cancellationToken)) return result;

        if (dryRun) { result.Success = true; return result; }

        var ms = new MemoryStream();
        Ged70Formatter.Write(doc, ms);
        byte[] newBytes = ms.ToArray();

        // citedByAnyItem was gathered from the ops' own fields before apply
        // ran, so a placeholder-keyed entry is still placeholder text; resolve
        // it to the real minted xref (state.CreatedSourceXrefs already holds
        // real xrefs) before checking which created sources are the ones
        // some item actually meant to cite.
        var citedByAnyItemResolved = citedByAnyItem.Select(state.Resolve).ToHashSet(StringComparer.Ordinal);
        Verify(newBytes, beforeCounts, state.Deltas,
               state.CreatedSourceXrefs.Intersect(citedByAnyItemResolved), result);
        if (result.Errors.Count > 0) return result;

        result.Deltas = state.Deltas;
        result.MintedXrefs = state.MintedXrefs;
        result.CopiedSources = state.CopiedSources;
        result.OutputBytes = newBytes;
        result.Success = true;
        return result;
    }

    /// <summary>Record tags whose changes are worth a CHAN change-date stamp.</summary>
    private static readonly HashSet<string> ChanEligibleTags =
        new(StringComparer.Ordinal) { "INDI", "FAM", "SOUR", "SNOTE", "REPO", "OBJE" };

    /// <summary>
    /// Subproject F: upsert <c>CHAN / DATE / TIME</c> on every level-0 record this
    /// run touched in place, using <see cref="ApplyState.UtcNow"/>. Runs only on
    /// the mutating path (never validate/dry-run — the caller returns before this
    /// point otherwise) and only for records still present in the document — a
    /// record removed by this run has no CHAN left to stamp. The CHAN upsert
    /// itself is not tracked as a mutation or touch, so it cannot perpetuate
    /// itself across re-runs.
    /// </summary>
    private static void StampChangeDates(ApplyState state, List<string> log)
    {
        string date = NodeBuilder.PadDay(
            state.UtcNow.ToString("d MMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant());
        string time = state.UtcNow.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "Z";

        // Iterate in document order (TouchedRoots is a hash set) so stamping and
        // its log lines are deterministic; a record removed by this run is no
        // longer in Records and is skipped by construction.
        foreach (var root in state.Doc.Records)
        {
            if (!state.TouchedRoots.Contains(root)) continue;
            if (!ChanEligibleTags.Contains(root.Tag)) continue;

            var chan = root.FirstChild("CHAN");
            if (chan is null)
            {
                chan = NodeBuilder.NewNode(1, "CHAN", "");
                NodeBuilder.Attach(root, chan);
            }

            var dateNode = chan.FirstChild("DATE");
            if (dateNode is null)
            {
                dateNode = NodeBuilder.NewNode(2, "DATE", date);
                NodeBuilder.Attach(chan, dateNode);
            }
            else
            {
                dateNode.SetValue(date);
            }

            var timeNode = dateNode.FirstChild("TIME");
            if (timeNode is null)
                NodeBuilder.Attach(dateNode, NodeBuilder.NewNode(3, "TIME", time));
            else
                timeNode.SetValue(time);

            log.Add($"stamped CHAN on {root.Xref}");
        }
    }

    /// <summary>Two-way linking: every partner placed by a relationship op gets a FAMS.</summary>
    private static void ApplyFamsBackLinks(ApplyState state, List<string> log)
    {
        foreach (var (indiXref, fams) in state.PendingFams)
        {
            var indi = state.Doc.ByXref[indiXref];
            var missing = fams
                .Where(f => !indi.Children.Any(c => c.Tag == "FAMS" && c.Value == f))
                .ToList();
            if (missing.Count == 0) continue;

            // file convention: FAMS before FAMC; keep UID last on new records
            int anchor = indi.Children.FindIndex(c => c.Tag is "FAMC" or "UID");
            foreach (var (fam, i) in missing.Select((f, i) => (f, i)))
                NodeBuilder.Attach(indi, NodeBuilder.NewNode(1, "FAMS", fam),
                                   at: anchor < 0 ? null : anchor + i);
            state.Mutated();
            state.Touch(indi);
            log.Add($"FAMS back-link(s) {string.Join(", ", missing)} on {indiXref}");
        }
    }

    /// <summary>Two-way linking: every child placed by a relationship op gets a FAMC.</summary>
    private static void ApplyFamcBackLinks(ApplyState state, List<string> log)
    {
        foreach (var (indiXref, famcs) in state.PendingFamc)
        {
            var indi = state.Doc.ByXref[indiXref];
            var missing = famcs
                .Where(f => !indi.Children.Any(c => c.Tag == "FAMC" && c.Value == f))
                .ToList();
            if (missing.Count == 0) continue;

            // file convention: FAMC follows FAMS and precedes the trailing UID
            int anchor = indi.Children.FindIndex(c => c.Tag == "UID");
            foreach (var (fam, i) in missing.Select((f, i) => (f, i)))
                NodeBuilder.Attach(indi, NodeBuilder.NewNode(1, "FAMC", fam),
                                   at: anchor < 0 ? null : anchor + i);
            state.Mutated();
            state.Touch(indi);
            log.Add($"FAMC back-link(s) {string.Join(", ", missing)} on {indiXref}");
        }
    }

    // -------------------------------------------------------------------------
    // Verification — runs on the serialized bytes before anything hits disk
    // -------------------------------------------------------------------------

    private static void Verify(byte[] newBytes, Dictionary<string, int> beforeCounts,
                               Dictionary<string, int> expectedDeltas,
                               IEnumerable<string> createdCitedSourceXrefs, ApplyResult result)
    {
        var reparsed = Ged70Parser.Read(new MemoryStream(newBytes));

        var ms = new MemoryStream();
        Ged70Formatter.Write(reparsed, ms);
        if (!ms.ToArray().SequenceEqual(newBytes))
            result.Errors.Add("round-trip serialization is not byte-stable");

        var defined = new HashSet<string>(reparsed.ByXref.Keys, StringComparer.Ordinal) { "@VOID@" };
        foreach (var root in reparsed.Records)
            VerifyPointers(root, defined, result.Errors);

        var afterCounts = CountRecords(reparsed);
        foreach (var tag in beforeCounts.Keys.Union(afterCounts.Keys))
        {
            int delta = afterCounts.GetValueOrDefault(tag) - beforeCounts.GetValueOrDefault(tag);
            int expected = expectedDeltas.GetValueOrDefault(tag);
            if (delta != expected)
                result.Errors.Add($"record count {tag}: expected {expected:+0;-0;+0}, got {delta:+0;-0;+0}");
        }

        // Defense-in-depth backstop behind the newSources[] citation filtering in Run:
        // a SOUR record this run created, that some item in the changeset intended to
        // cite, should actually be cited somewhere. Only sources some item cites are
        // checked — one nothing in the changeset cites is deliberately created ahead of
        // citing it (see Run) and is not this check's concern. Likewise this only checks
        // records the run itself created, not pre-existing ones — an orphan the file
        // already carried is not this changeset's problem to fail on.
        foreach (var xref in createdCitedSourceXrefs)
        {
            if (!reparsed.ByXref.ContainsKey(xref)) continue;   // deleted later in the same run
            int citations = SourceCitations.Count(reparsed.Records, xref);
            if (citations == 0)
                result.Errors.Add($"orphan source {xref}: created with no citation anywhere in the file");
        }
    }

    private static void VerifyPointers(GedRecord rec, HashSet<string> defined, List<string> errors)
    {
        if (rec.Level > 0 && PointerPayload.IsMatch(rec.Value) && !defined.Contains(rec.Value))
            errors.Add($"dangling pointer {rec.Value} under {rec.Tag}");
        foreach (var child in rec.Children)
            VerifyPointers(child, defined, errors);
    }

    private static Dictionary<string, int> CountRecords(GedDocument doc)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var rec in doc.Records)
            counts[rec.Tag] = counts.GetValueOrDefault(rec.Tag) + 1;
        return counts;
    }

    /// <summary>
    /// Post-apply conformance/plausibility gate (Subproject D2, extended by
    /// the plausibility-checker design): the mutation is already on
    /// <see cref="ApplyState.Doc"/> in memory, before serialization — no need
    /// to reparse to check the *after* state. Only *new* findings (occurrence
    /// count higher than the baseline) count; a pre-existing Warning the file
    /// already carried is not this changeset's problem, and a changeset that
    /// removes a diagnostic is always welcome. Fills
    /// <see cref="ApplyResult.Changes"/> and <see cref="ApplyResult.NewDiagnostics"/>,
    /// logs non-Error findings as conformance notes, and returns false when
    /// the changeset introduces an Error-severity finding.
    ///
    /// GEN301 (possible duplicate) is the one rule here expensive enough to
    /// matter: an all-pairs sweep of a large same-surname bucket is
    /// O(bucket^2), which on a real family study's own most common surname
    /// is minutes of work -- run twice (before and after) on every call,
    /// regardless of what the changeset touches. The duplicate-check scope
    /// restricts it to the people this run actually created or modified
    /// (TouchedRoots), queried one at a time against their full bucket --
    /// the same shape find_person already uses, fast for the same reason.
    /// A pair where neither member is in scope can't newly appear in this
    /// diff either way (see PossibleDuplicateRule),
    /// so omitting it costs nothing. This does mean a fresh reparse of
    /// <paramref name="originalBytes"/> for the "before" side, since Doc is
    /// already mutated by now -- one O(n) parse is negligible next to the
    /// O(bucket^2) sweep it replaces.
    /// </summary>
    private static bool PostApplyGatePasses(
        byte[] originalBytes, ApplyState state, ApplyResult result, CancellationToken cancellationToken)
    {
        var touchedIndiXrefs = state.TouchedRoots
            .Where(r => r.Tag == "INDI" && r.Xref is not null)
            .Select(r => r.Xref!)
            .ToHashSet(StringComparer.Ordinal);
        cancellationToken.ThrowIfCancellationRequested();
        var beforeDoc = Ged70Parser.Read(new MemoryStream(originalBytes));
        result.Changes = TreeChanges.Between(
            beforeDoc, state.Doc, state.TouchedRoots, BiographyCredit.Find(beforeDoc, state.Doc, state));
        result.Before = beforeDoc;
        result.After = state.Doc;
        var beforeDiags = AllDiagnostics(beforeDoc, touchedIndiXrefs, cancellationToken);
        var afterDiags = AllDiagnostics(state.Doc, touchedIndiXrefs, cancellationToken);
        var newDiags = ConformanceChecker.DiffDiagnostics(beforeDiags, afterDiags);
        // Apply-time advisories (GEN201 specificity loss) are new by
        // construction — they exist only because this run replaced a value —
        // so they join the diff directly instead of a before/after compare.
        newDiags.AddRange(state.Advisories);
        result.NewDiagnostics = newDiags;

        var newErrors = newDiags.Where(d => d.Severity == GedDiagnosticSeverity.Error).ToList();
        if (newErrors.Count > 0)
        {
            foreach (var d in newErrors)
                result.Errors.Add($"conformance regression: {d.Code} {d.Xref} {d.Tag}: {d.Message}");
            return false;
        }
        foreach (var d in newDiags.Where(d => d.Severity != GedDiagnosticSeverity.Error))
            result.Log.Add($"conformance note: {d.Code} {d.Xref} {d.Tag}: {d.Message}");
        return true;
    }

    /// <summary>
    /// Conformance and plausibility diagnostics together, for the before/after
    /// diff gate: <see cref="ConformanceChecker"/> stays conformance-only, but
    /// every call site that diffs it against a baseline gets
    /// <see cref="PlausibilityChecker"/>'s findings too.
    /// <paramref name="duplicateCheckScope"/> is threaded straight through to
    /// <see cref="PlausibilityChecker.Check"/> to keep GEN301 fast — see this
    /// method's call sites above. <paramref name="cancellationToken"/> is
    /// threaded straight through to both checkers.
    /// </summary>
    private static List<GedDiagnostic> AllDiagnostics(
        GedDocument doc, IReadOnlySet<string> duplicateCheckScope, CancellationToken cancellationToken) =>
        [.. ConformanceChecker.Check(doc, cancellationToken),
         .. PlausibilityChecker.Check(doc, duplicateCheckScope, cancellationToken)];
}

/// <summary>Outcome of a changeset application: log, errors, record-count deltas.</summary>
public sealed class ApplyResult
{
    public bool Success { get; internal set; }
    public List<string> Log { get; } = [];
    public List<string> Errors { get; } = [];
    public Dictionary<string, int> Deltas { get; internal set; } = [];
    public byte[]? OutputBytes { get; internal set; }

    /// <summary>
    /// Placeholder token → real minted xref for every new record this run
    /// created, or resolved to an existing source that is the same document.
    /// Empty for a validation failure.
    /// </summary>
    public Dictionary<string, string> MintedXrefs { get; internal set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Original source xref → the source used in its place, for every shared
    /// source an item updated: a fresh copy, or an existing source that was
    /// exactly the updated one. The original itself is never changed.
    /// </summary>
    public Dictionary<string, string> CopiedSources { get; internal set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The post-apply gate's own diagnostics -- conformance and plausibility
    /// findings this run newly introduced (<see cref="ConformanceChecker.DiffDiagnostics"/>
    /// against the pre-apply baseline), whether or not they blocked the run.
    /// Empty when validation failed before the in-memory apply ran, or the
    /// run was an all-no-op. Set on both the dry-run and mutating paths, so
    /// check_plausibility can read it from a dry run without writing anything.
    /// </summary>
    public List<GedDiagnostic> NewDiagnostics { get; internal set; } = [];

    /// <summary>
    /// What the run changed in the tree (facts written, name changes, family
    /// membership), diffed from the records it touched. <see cref="TreeChanges.None"/>
    /// when validation failed or the run was an all-no-op.
    /// </summary>
    public TreeChanges Changes { get; internal set; } = TreeChanges.None;

    /// <summary>The document <see cref="Changes"/> was diffed from; null when <see cref="Changes"/> is <see cref="TreeChanges.None"/>.</summary>
    public GedDocument? Before { get; internal set; }

    /// <summary>The document as the run left it in memory, written or not; null when <see cref="Changes"/> is <see cref="TreeChanges.None"/>.</summary>
    public GedDocument? After { get; internal set; }

    /// <summary>What the selected ops remove when every one of them only strips a citation's quoted text; otherwise null.</summary>
    public QuotationStrip? QuotationStrip { get; internal set; }

    /// <summary>How many pages the selected ops rewrite when every one of them only removes a part of a citation's page; otherwise null.</summary>
    public PageStrip? PageStrip { get; internal set; }
    /// <summary>What each item wrote; null when validation failed before the in-memory apply ran.</summary>
    internal ApplyJournal? Journal { get; set; }

    /// <summary>The document the in-memory apply left, also when it changed nothing; null when it never ran.</summary>
    internal GedDocument? Applied { get; set; }
}
