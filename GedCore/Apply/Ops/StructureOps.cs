using System.Text.Json;
using GedCore.Grammar;

namespace GedCore.Apply;

/// <summary>
/// Creates or updates any structure of the file, addressed by a path from its record, for what no dedicated op writes.
/// </summary>
public sealed class CreateOrUpdateStructureOp : ChangeOp
{
    static readonly Dictionary<string, string> RecordPrefixes = new(StringComparer.Ordinal) { ["REPO"] = "R", ["SUBM"] = "U", ["SNOTE"] = "N" };

    public override string Kind => "createOrUpdateStructure";

    public required string Record { get; init; }
    public string? RecordType { get; init; }
    public IReadOnlyList<PathStep> Path { get; init; } = [];
    public string? Value { get; init; }
    public bool Add { get; init; }
    public IReadOnlyList<SubStructure> Substructures { get; init; } = [];

    internal static CreateOrUpdateStructureOp Read(JsonElement el) => new()
    {
        Record = JsonRead.Req(el, "record", "createOrUpdateStructure"),
        RecordType = JsonRead.Str(el, "recordType"),
        Path = PathStep.ReadList(el),
        Value = JsonRead.Str(el, "value"),
        Add = JsonRead.Bool(el, "add"),
        Substructures = SubStructure.ReadList(el, "substructures"),
    };

    private string Context => $"{Kind} {StructureRules.Context(Record, Path)}";

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        if (RecordType is not null)
        {
            if (!RecordPrefixes.ContainsKey(RecordType) && !StructureRules.IsExtension(RecordType))
                errors.Add($"{Context}: recordType is REPO, SUBM, SNOTE or an extension tag; people, families, sources and media have their own ops");
            if (!Placeholder.IsPlaceholder(Record)) errors.Add($"{Context}: a new record is named by a @New<token>@ placeholder");
            ctx.Planned.Add(Record);
        }
        else if (Record != "HEAD" && !ctx.Known(Record) && !Placeholder.IsPlaceholder(Record))
            errors.Add($"{Context}: target not in file");
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        var tree = new StructureTree(state, Context);
        var record = tree.Record(Record);
        if (record is null)
        {
            Create(state, tree, log);
            return;
        }

        if (StructureRules.Reserved(record.Node.Tag, [.. Path.Select(p => p.Tag)]) is { } reserved && !Unchanged(tree, record))
            throw tree.Refused(reserved);
        if (Path.Count == 0) UpdateRecord(state, tree, record, log);
        else Upsert(state, tree, record, log);
    }

    private void Create(ApplyState state, StructureTree tree, List<string> log)
    {
        if (RecordType is null || Path.Count > 0) throw tree.Refused("no such record; give recordType and no path to create one");
        string? type = StructureRules.IsExtension(RecordType) ? null : Gedcom7Grammar.Child(Gedcom7Grammar.Root, RecordType);
        var built = tree.Build(0, RecordType, type, Value ?? "", Substructures);
        if (Held(state, built) is { } same)
        {
            state.MintedXrefs[Record] = same;
            log.Add($"{Context}: no-op ({same} already holds this)");
            return;
        }
        string xref = state.MintXref(RecordPrefixes.GetValueOrDefault(RecordType, "X"), Record);
        var record = new GedRecord(0, xref, RecordType, built.Value);
        foreach (var child in built.Children) NodeBuilder.Attach(record, child);
        state.AddRecord(RecordType, record);
        log.Add($"{Context}: created {RecordType} {xref}");
    }

    // A record that already states everything asked for, so a second run adds no twin.
    private static string? Held(ApplyState state, GedRecord built) =>
        state.Doc.Records.FirstOrDefault(r => r.Tag == built.Tag && r.Xref is not null && r.FullValue() == built.FullValue()
            && built.Children.Where(c => c.Tag != "CONT")
                .All(c => r.ChildrenByTag(c.Tag).Any(held => held.FullValue() == c.FullValue())))?.Xref;

    private bool Unchanged(StructureTree tree, TypedNode record)
    {
        if (Path.Count == 0 || tree.Parent(record, Path) is not { } parent) return false;
        return Value is not null && tree.Matching(parent.Node, Path[^1] with { Value = Value }).Count > 0;
    }

    private void UpdateRecord(ApplyState state, StructureTree tree, TypedNode record, List<string> log)
    {
        if (RecordType is not null) throw tree.Refused("the record already exists");
        if (Value is null || record.Node.FullValue() == state.Resolve(Value))
        {
            log.Add($"{Context}: no-op (nothing to change)");
            return;
        }
        if (record.Type is not null && Gedcom7Grammar.PayloadOf(record.Type).Length == 0) throw tree.Refused($"{record.Node.Tag} takes no value");
        tree.Write(record.Node, record.Type, Value);
        Changed(state, record.Node, log, "updated");
    }

    private void Upsert(ApplyState state, StructureTree tree, TypedNode record, List<string> log)
    {
        var last = Path[^1];
        var parent = tree.Parent(record, Path) ?? throw tree.Refused("the structure to write under is not there; create it first");
        var type = StructureRules.TypeOf(parent.Type, last.Tag, Context);
        var found = tree.Matching(parent.Node, last);
        var held = Value is null ? null : tree.Matching(parent.Node, last with { Value = Value }).FirstOrDefault();

        if (!Add && found.Count == 1)
        {
            Update(state, tree, found[0], type, log);
            return;
        }
        if (held is not null)
        {
            Update(state, tree, held, type, log);
            return;
        }
        if (!Add && found.Count > 1) throw tree.Refused($"{found.Count} {last.Tag} structures are there; select one by value, or set add");
        if (last.Value is not null && !Add) throw tree.Refused($"no {last.Tag} holds \"{last.Value}\"");
        if (parent.Type is not null && type is not null && !Gedcom7Grammar.CardinalityOf(parent.Type, type).Many
            && parent.Node.FirstChild(last.Tag) is not null)
            throw tree.Refused($"{parent.Node.Tag} takes one {last.Tag}");

        var built = tree.Build(parent.Node.Level + 1, last.Tag, type, Value ?? "", Substructures);
        NodeBuilder.Attach(parent.Node, built);
        Changed(state, parent.Node, log, "added");
    }

    private void Update(ApplyState state, StructureTree tree, GedRecord node, string? type, List<string> log)
    {
        if (Substructures.Any(s => !node.ChildrenByTag(s.Tag).Any(c => c.FullValue() == state.Resolve(s.Value))))
            throw tree.Refused("substructures are written with a new structure; write one already there by its own path");
        if (Value is null || node.FullValue() == state.Resolve(Value))
        {
            log.Add($"{Context}: no-op (already there)");
            return;
        }
        string was = node.FullValue();
        tree.Write(node, type, Value);
        Changed(state, node, log, $"\"{was}\" replaced");
    }

    private void Changed(ApplyState state, GedRecord node, List<string> log, string what)
    {
        state.Mutated();
        state.Touch(node);
        log.Add($"{Context}: {what}");
    }
}

/// <summary>Deletes any structure of the file, or a record that nothing points to and no dedicated op deletes.</summary>
public sealed class DeleteStructureOp : ChangeOp
{
    static readonly Dictionary<string, string> DedicatedDeletes = new(StringComparer.Ordinal)
    { ["INDI"] = "deletePerson", ["FAM"] = "deleteFamily", ["SOUR"] = "deleteSource", ["OBJE"] = "deleteMedia" };

    public override string Kind => "deleteStructure";

    public required string Record { get; init; }
    public IReadOnlyList<PathStep> Path { get; init; } = [];

    internal static DeleteStructureOp Read(JsonElement el) => new()
    {
        Record = JsonRead.Req(el, "record", "deleteStructure"),
        Path = PathStep.ReadList(el),
    };

    private string Context => $"{Kind} {StructureRules.Context(Record, Path)}";

    internal override void Validate(ResolutionContext ctx, List<string> errors)
    {
        if (Record == "HEAD" && Path.Count == 0) errors.Add($"{Context}: every file has a header");
    }

    internal override void Apply(ApplyState state, List<string> log)
    {
        var tree = new StructureTree(state, Context);
        if (tree.Record(Record) is not { } record || (Path.Count == 0 ? DeleteRecord(state, tree, record.Node) : DeleteBelow(state, tree, record)) is false)
            log.Add($"{Context}: no-op (not there)");
        else
            log.Add($"{Context}: deleted");
    }

    private static bool DeleteRecord(ApplyState state, StructureTree tree, GedRecord record)
    {
        if (DedicatedDeletes.TryGetValue(record.Tag, out var op)) throw tree.Refused($"use {op}");
        var referrers = state.Doc.Records.Where(r => r != record && PointsTo(r, record.Xref!)).Select(r => r.Xref ?? r.Tag).ToList();
        if (referrers.Count > 0)
            throw tree.Refused($"{string.Join(", ", referrers)} still point to it; delete those pointers first");
        state.RemoveRecord(record);
        return true;
    }

    private static bool PointsTo(GedRecord node, string xref) => node.Children.Any(c => c.Value == xref || PointsTo(c, xref));

    private bool DeleteBelow(ApplyState state, StructureTree tree, TypedNode record)
    {
        if (StructureRules.Reserved(record.Node.Tag, [.. Path.Select(p => p.Tag)]) is { } reserved) throw tree.Refused(reserved);
        var last = Path[^1];
        if (tree.Parent(record, Path) is not { } parent) return false;
        var found = tree.Matching(parent.Node, last);
        if (found.Count == 0) return false;
        if (found.Count > 1) throw tree.Refused($"{found.Count} {last.Tag} structures match; give the value of the one meant");

        var type = StructureRules.TypeOf(parent.Type, last.Tag, Context);
        if (parent.Type is not null && type is not null && Gedcom7Grammar.CardinalityOf(parent.Type, type).Required
            && parent.Node.ChildrenByTag(last.Tag).Count() == 1)
            throw tree.Refused($"{parent.Node.Tag} requires a {last.Tag}; delete the {parent.Node.Tag} instead");

        parent.Node.Children.Remove(found[0]);
        state.Mutated();
        state.Touch(parent.Node);
        return true;
    }
}
