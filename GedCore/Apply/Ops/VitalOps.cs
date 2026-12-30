using System.Text.Json;
using GedCore.Validate;

namespace GedCore.Apply;

/// <summary>
/// CreateOrUpdate for the Vital noun: a dated/placed event (BIRT, DEAT, MARR,
/// CENS, BURI, …) or a text-payload fact (NAME) on a person or family record.
/// Key: (record, fact tag [, match selector]). Absent → create; every
/// requested field equal → no-op; different → replace unconditionally,
/// logging the old value. Fields the request omits are left untouched.
///
/// A repeatable fact (CENS, RESI, OCCU… — anything not in
/// <see cref="SingleValuedFacts"/>) is protected: with no <c>match</c>, an op
/// that would overwrite an existing instance's value is refused at validation
/// so a second occurrence can never silently clobber the first. Add a new
/// instance with <c>"mode":"add"</c>; update a specific one with <c>match</c>.
/// </summary>
public sealed class CreateOrUpdateVitalOp : ChangeOp
{
    public override string Kind => "createOrUpdateVital";

    public required string Record { get; init; }
    public required string Fact { get; init; }
    public required EventValue Value { get; init; }
    public FactMatch? Match { get; init; }

    /// <summary>"upsert" (default) updates a matched/sole instance or creates when
    /// absent; "add" creates a new instance unless one with the same value, date
    /// and place is already present, which gains the citations instead ("cited
    /// existing"). "add" forbids "match".</summary>
    public string Mode { get; init; } = "upsert";

    /// <summary>The fields to take off the held fact: "value", "date", "place".</summary>
    public IReadOnlyList<string> Remove { get; init; } = [];

    public IReadOnlyList<SubStructure> Substructures { get; init; } = [];
    public IReadOnlyList<Citation> Citations { get; init; } = [];

    /// <summary>Disposition of citations already on the fact when its value is replaced.</summary>
    public string ReplacedCitations { get; init; } = "keep";

    internal override IEnumerable<string> CitedSources => Citations.Select(c => c.Source);

    /// <summary>
    /// Vital tags that occur at most once per record, where a no-match op
    /// correctly updates the sole instance in place. Every other tag is treated
    /// as repeatable and gets the no-overwrite guard (see class summary).
    /// </summary>
    private static readonly HashSet<string> SingleValuedFacts = new(StringComparer.OrdinalIgnoreCase)
    { "BIRT", "DEAT", "CHR", "BAPM", "BURI", "CREM", "SEX", "NAME", "MARR", "DIV" };

    /// <summary>A standard fact or an extension tag; a link, citation, note or media tag has ops of its own.</summary>
    internal static bool IsFactTag(string tag) => tag.StartsWith('_') || Facts.Contains(tag);

    internal static bool IsSingleValued(string tag) => SingleValuedFacts.Contains(tag);

    /// <summary>
    /// The GEDCOM 7 tags a vital can carry: the standard individual and family events and attributes, plus NAME and SEX.
    /// LDS ordinances are left out because their structure is not an event's.
    /// </summary>
    public static readonly IReadOnlyList<string> Facts =
    [
        "NAME", "SEX",
        "ADOP", "BAPM", "BARM", "BASM", "BIRT", "BLES", "BURI", "CENS", "CHR", "CHRA", "CONF", "CREM", "DEAT", "EMIG",
        "FCOM", "GRAD", "IMMI", "NATU", "ORDN", "PROB", "RETI", "WILL", "EVEN",
        "CAST", "DSCR", "EDUC", "IDNO", "NATI", "NCHI", "NMR", "OCCU", "PROP", "RELI", "RESI", "SSN", "TITL", "FACT",
        "ANUL", "DIV", "DIVF", "ENGA", "MARB", "MARC", "MARL", "MARR", "MARS",
    ];

    internal static CreateOrUpdateVitalOp Read(JsonElement el) => new()
    {
        Record = JsonRead.Req(el, "record", "createOrUpdateVital"),
        Fact = JsonRead.Req(el, "fact", "createOrUpdateVital"),
        Value = EventValue.ReadFact(el)
                ?? (el.TryGetProperty("remove", out _) ? new EventValue(null, null, null)
                    : throw new JsonException("createOrUpdateVital: one of 'value', 'date', 'place' or 'remove' is required")),
        Remove = JsonRead.StrArray(el, "remove"),
        Match = FactMatch.Read(el, "match"),
        Mode = JsonRead.Str(el, "mode") ?? "upsert",
        Substructures = SubStructure.ReadList(el, "substructures"),
        Citations = Citation.ReadAll(el),
        ReplacedCitations = JsonRead.Str(el, "replacedCitations") ?? "keep",
    };

    private string Context => $"{Kind} {Fact} on {Record}";

    /// <summary>Set when another op delegates to this one, so its log lines name the real author.</summary>
    internal string? DelegatedBy { get; init; }

    private string LogContext => DelegatedBy is null ? Context : $"{Context} (via {DelegatedBy})";

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        ProseXrefGuard.Check(Context, "value", Value.Text, errors);
        if (OpChecks.RejectVoid(Context, Record, errors)) return;
        if (!ctx.Known(Record)) { errors.Add($"{Context}: target not in file"); return; }
        if (OpChecks.RejectNonFact(ctx, Context, Record, Fact, errors)) return;
        OpChecks.RejectFamilyEventOnPerson(ctx, Context, Record, Fact, errors);
        OpChecks.CitationsValid(ctx, Context, Citations, errors);
        if (ReplacedCitations is not ("keep" or "drop"))
            errors.Add($"{Context}: replacedCitations must be keep or drop");
        if (Mode is not ("upsert" or "add"))
            errors.Add($"{Context}: mode must be upsert or add");
        if (Mode == "add" && Match is not null)
            errors.Add($"{Context}: mode \"add\" cannot be combined with \"match\" — add always creates a new instance");
        foreach (var sub in Substructures.Where(s => s.Value.Length == 0 && s.Tag is "DATE" or "PLAC" or "SOUR"))
            errors.Add($"{Context}: substructure {sub.Tag} cannot be removed here; it is written by its own field");

        RemovalsValid(errors);

        var target = ctx.Existing(Record);
        if (target is null) return;   // created by an earlier op; nothing to inspect yet

        var res = Resolve.Fact(target, Fact, Match);
        if (Mode == "add")
            return;   // add always creates (or no-ops on an identical re-run); no selector to satisfy
        if (res.Ambiguous)
            errors.Add($"{Context}: ambiguous — {res.MatchCount} {Fact} facts match; refine \"match\"{Handles.Choices(target, Fact)}");
        else if (res.Fact is null && Match is not null && FactSatisfyingRequest(target) is null)
            errors.Add($"{Context}: no {Fact} matches \"match\"{Handles.Choices(target, Fact)}");
        else if (Remove.Count > 0 && res.Fact is null && FactSatisfyingRequest(target) is null)
            errors.Add($"{Context}: no {Fact} to remove {string.Join(" or ", Remove)} from");
        else if (Match is null && res.Fact is not null && !SingleValuedFacts.Contains(Fact)
                 && PendingValueUpdates(res.Fact).Any(u => u.Replaces))
            errors.Add(
                $"{Context}: {Fact} may occur more than once and {res.TagCount} already exist on " +
                $"{Record}; a no-match createOrUpdateVital would overwrite an existing value. Add " +
                $"\"match\" to update a specific instance, or \"mode\":\"add\" to add a new one");
    }

    private void RemovalsValid(List<string> errors)
    {
        if (Remove.Count == 0) return;
        if (Mode == "add") errors.Add($"{Context}: mode \"add\" creates a fact, which has nothing to remove");
        foreach (var field in Remove.Where(f => Given(f) is not null))
            errors.Add($"{Context}: {field} is both given and removed; do one");
    }

    private string? Given(string field) => field switch { "value" => Value.Text, "date" => Value.Date, _ => Value.Place };

    /// <summary>
    /// A fact instance already in the requested state. When the match
    /// selector misses (it names the pre-update value), a satisfied instance
    /// means a previous run applied this op — the re-run degrades to a no-op
    /// instead of failing, keeping whole-changeset re-runs idempotent.
    /// </summary>
    private GedRecord? FactSatisfyingRequest(GedRecord target) =>
        target.ChildrenByTag(Fact).FirstOrDefault(f =>
            (Value.Text is null || f.Value == GedRecord.EscapeAtSign(Value.Text)) &&
            (Value.Date is null || f.FirstChild("DATE")?.Value == NodeBuilder.PadDay(Value.Date)) &&
            (Value.Place is null || f.FirstChild("PLAC")?.Value == Value.Place) &&
            Remove.All(field => Held(f, field) is null));

    private static string? Held(GedRecord fact, string field) => field switch
    {
        "value" => fact.Value.Length > 0 ? fact.PayloadValue : null,
        "date" => fact.FirstChild("DATE")?.Value,
        _ => fact.FirstChild("PLAC")?.Value,
    };

    private IEnumerable<string> RemoveFields(ApplyState state, GedRecord target, GedRecord fact)
    {
        foreach (var field in Remove)
        {
            if (Held(fact, field) is not { } held) continue;
            if (field == "value") fact.SetValue("");
            else fact.Children.Remove(fact.FirstChild(field == "date" ? "DATE" : "PLAC")!);
            state.Mutated();
            state.Touch(target);
            yield return $"{field} '{held}' removed";
        }
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        var target = state.Doc.ByXref[state.Resolve(Record)];
        var citations = state.ResolveCitations(Citations);
        var res = Resolve.Fact(target, Fact, Match);
        if (Remove.Count > 0 && res.Fact is null && FactSatisfyingRequest(target) is null)
            throw new InvalidOperationException($"{Context}: no {Fact} to remove {string.Join(" or ", Remove)} from");
        var existingFact = Mode == "add"
            ? FactSatisfyingRequest(target)   // add: create unless an identical instance is already present (re-run)
            : res.Fact ?? (Match is not null ? FactSatisfyingRequest(target) : null);

        if (existingFact is null) CreateFact(state, target, citations, log);
        else UpdateFact(state, target, existingFact, citations, log, Mode == "add" ? FactUpdate.CiteExisting : FactUpdate.Update);
    }

    private void CreateFact(ApplyState state, GedRecord target, IReadOnlyList<Citation> citations, List<string> log)
    {
        var fact = NodeBuilder.EventNode(1, Fact, Value, citations, Substructures);
        NodeBuilder.InsertFact(target, fact);
        state.Mutated();
        state.Touch(target);
        state.FactWritten(new JournaledFact(state.CurrentItem, state.CurrentOp ?? this, target.Xref!, Fact, fact, citations)
        {
            WrittenDate = Value.Date, WrittenPlace = Value.Place, WrittenValue = Value.Text,
        });
        log.Add($"{LogContext}: created" + string.Concat(citations.Select(c => $"; {NodeBuilder.DescribeCitation(c)}")));
    }

    /// <summary>
    /// For each tag the op names, the fact ends up holding exactly the values given for it: other values of that
    /// tag are removed, missing ones added. An empty value removes the tag altogether.
    /// </summary>
    private IEnumerable<string> ReconcileSubstructures(ApplyState state, GedRecord target, GedRecord fact)
    {
        foreach (var group in Substructures.GroupBy(s => s.Tag))
        {
            var wanted = group.Select(s => s.Value).Where(v => v.Length > 0).ToList();
            foreach (var stale in fact.ChildrenByTag(group.Key).Where(c => !wanted.Contains(c.Value)).ToList())
            {
                fact.Children.Remove(stale);
                state.Mutated();
                state.Touch(target);
                yield return $"{group.Key} removed '{stale.Value}'";
            }
            foreach (var value in wanted.Where(v => !fact.ChildrenByTag(group.Key).Any(c => c.Value == v)))
            {
                NodeBuilder.Attach(fact, NodeBuilder.NewNode(fact.Level + 1, group.Key, value), at: 0);
                state.Mutated();
                state.Touch(target);
                yield return $"{group.Key} added '{value}'";
            }
        }
    }

    /// <summary>How the log names what an op did to an instance it lands on.</summary>
    private sealed record FactUpdate(string Outcome)
    {
        public static readonly FactUpdate Update = new("updated");

        // An add that finds its instance already held only cites it.
        public static readonly FactUpdate CiteExisting = new("cited existing");
    }

    private void UpdateFact(ApplyState state, GedRecord target, GedRecord existingFact,
                            IReadOnlyList<Citation> citations, List<string> log, FactUpdate style)
    {
        var updates = PendingValueUpdates(existingFact);
        bool changesValue = updates.Count > 0 || Remove.Any(field => Held(existingFact, field) is not null);
        var removed = changesValue && ReplacedCitations == "drop" ? HeldCitations(existingFact) : [];
        string? disposition = changesValue
            ? NodeBuilder.DisposeCitations(state, target, existingFact, ReplacedCitations)
            : null;
        foreach (var update in updates)
        {
            update.Write();
            state.Mutated();
            state.Touch(target);
            if (update.LessSpecific is not null)
                state.Advisories.Add(new GedDiagnostic(GedDiagnosticSeverity.Warning, SpecificityLoss.Code,
                    $"{update.LessSpecific}; {SpecificityLoss.Advice}", target.Xref, Fact));
        }
        state.FactWritten(Updated(state, target, existingFact, citations, updates, removed));

        var changes = updates.Select(u => u.Description).ToList();
        if (disposition is not null) changes.Add(disposition);
        changes.AddRange(RemoveFields(state, target, existingFact));
        changes.AddRange(ReconcileSubstructures(state, target, existingFact));
        changes.AddRange(CitationReconciler.Upsert(state, existingFact, citations, Context));

        log.Add(changes.Count > 0
            ? $"{LogContext}: {style.Outcome} ({string.Join("; ", changes)})"
            : $"{LogContext}: no-op (already matches)");
    }

    // The journal entry of an update: only the fields it wrote, and the citations it removed.
    private JournaledFact Updated(ApplyState state, GedRecord target, GedRecord fact, IReadOnlyList<Citation> citations,
                                  List<ValueUpdate> updates, List<RemovedCitation> removed) =>
        new(state.CurrentItem, state.CurrentOp ?? this, target.Xref!, Fact, fact, citations)
        {
            WrittenDate = updates.Any(u => u.Field == "DATE") ? Value.Date : null,
            WrittenPlace = updates.Any(u => u.Field == "PLAC") ? Value.Place : null,
            WrittenValue = updates.Any(u => u.Field == "VALUE") ? Value.Text : null,
            Removed = removed,
            Replaced = updates.Any(u => u.Replaces) ? string.Join("; ", updates.Where(u => u.Replaces).Select(u => u.Description)) : null,
            LessSpecific = updates.Any(u => u.LessSpecific is not null),
        };

    private sealed record ValueUpdate(string Field, string Description, bool Replaces, Action Write, string? LessSpecific = null);

    private static List<RemovedCitation> HeldCitations(GedRecord fact) =>
        [.. fact.ChildrenByTag("SOUR").Select(c => new RemovedCitation(
            c.Value, c.FirstChild("PAGE")?.Value, int.TryParse(c.FirstChild("QUAY")?.Value, out int quay) ? quay : null))];

    /// <summary>
    /// Compare each requested value field against the fact and return the
    /// writes needed, with log descriptions carrying the replaced values.
    /// <c>Replaces</c> is true when the write overwrites an existing non-empty
    /// value (vs. filling a field the fact lacked) — the no-overwrite guard in
    /// <see cref="Validate"/> keys on it for repeatable facts.
    /// <c>LessSpecific</c> carries the GEN201 advisory text when the
    /// replacement loses specificity (see <see cref="SpecificityLoss"/>).
    /// </summary>
    private List<ValueUpdate> PendingValueUpdates(GedRecord fact)
    {
        var updates = new List<ValueUpdate>();
        if (Value.Text is not null && fact.Value != GedRecord.EscapeAtSign(Value.Text))
            updates.Add(new("VALUE", $"value '{fact.PayloadValue}' → '{Value.Text}'",
                            !string.IsNullOrEmpty(fact.Value),
                            () => fact.SetValue(GedRecord.EscapeAtSign(Value.Text))));
        if (Value.Date is not null &&
            DetailUpdate(fact, "DATE", NodeBuilder.PadDay(Value.Date), SpecificityLoss.IsLessSpecificDate) is { } date)
            updates.Add(date);
        if (Value.Place is not null &&
            DetailUpdate(fact, "PLAC", Value.Place, SpecificityLoss.IsLessSpecificPlace) is { } place)
            updates.Add(place);
        return updates;
    }

    /// <summary>
    /// The write needed to bring one event-detail node (DATE or PLAC) to the
    /// requested value: add when absent, replace when different (carrying the
    /// GEN201 advisory when <paramref name="isLessSpecific"/> says the
    /// replacement loses specificity), or null when already equal.
    /// </summary>
    private ValueUpdate? DetailUpdate(GedRecord fact, string tag, string requested,
                                      Func<string?, string?, bool> isLessSpecific)
    {
        var node = fact.FirstChild(tag);
        if (node is null)
            return new(tag, $"{tag} added '{requested}'", false,
                () => NodeBuilder.InsertEventDetail(fact, NodeBuilder.NewNode(fact.Level + 1, tag, requested)));
        if (node.Value == requested) return null;
        return new(tag, $"{tag} '{node.Value}' → '{requested}'", true, () => node.SetValue(requested),
            isLessSpecific(node.Value, requested)
                ? $"{Fact} {tag} '{node.Value}' replaced with less specific '{requested}'"
                : null);
    }
}

/// <summary>
/// Delete for the Vital noun: removes the whole fact subtree, its citations
/// with it. Absent fact → no-op.
/// </summary>
public sealed class DeleteVitalOp : ChangeOp
{
    public override string Kind => "deleteVital";

    public required string Record { get; init; }
    public required string Fact { get; init; }
    public FactMatch? Match { get; init; }

    internal static DeleteVitalOp Read(JsonElement el) => new()
    {
        Record = JsonRead.Req(el, "record", "deleteVital"),
        Fact = JsonRead.Req(el, "fact", "deleteVital"),
        Match = FactMatch.Read(el, "match"),
    };

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        if (!ctx.Known(Record)) { errors.Add($"{Kind} {Fact} on {Record}: target not in file"); return; }
        if (OpChecks.RejectNonFact(ctx, $"{Kind} {Fact} on {Record}", Record, Fact, errors)) return;
        var target = ctx.Existing(Record);
        if (target is not null && Resolve.Fact(target, Fact, Match).Ambiguous)
            errors.Add($"{Kind} {Fact} on {Record}: ambiguous — multiple {Fact} facts match; refine \"match\"{Handles.Choices(target, Fact)}");
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        // Validate accepts a Record that ctx.Known() resolves through the
        // placeholder plan (a record an earlier op in this changeset
        // created), so Apply must resolve it before using it as a doc key.
        var record = state.Resolve(Record);
        var target = state.Doc.ByXref[record];
        var res = Resolve.Fact(target, Fact, Match);
        if (res.Fact is null)
        {
            log.Add($"{Kind} {Fact} on {record}: no-op (absent)");
            return;
        }

        int cited = res.Fact.ChildrenByTag("SOUR").Count();
        target.Children.Remove(res.Fact);
        state.Mutated();
        state.Touch(target);
        log.Add($"{Kind} {Fact} on {record}: deleted" + (cited > 0 ? $" ({cited} citation(s) dropped)" : ""));
    }
}
