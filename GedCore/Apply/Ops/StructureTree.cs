using GedCore.Grammar;

namespace GedCore.Apply;

/// <summary>A record or structure of the live document with the GEDCOM 7 type it has; an extension has none.</summary>
internal sealed record TypedNode(GedRecord Node, string? Type);

/// <summary>Finds, writes and builds structures for the generic ops, refusing what GEDCOM 7 does not allow.</summary>
internal sealed class StructureTree(ApplyState state, string context)
{
    public TypedNode? Record(string xref)
    {
        var node = xref == "HEAD"
            ? state.Doc.Records.FirstOrDefault(r => r.Tag == "HEAD")
            : state.Doc.ByXref.GetValueOrDefault(state.Resolve(xref));
        if (node is null) return null;
        return new TypedNode(node, StructureRules.IsExtension(node.Tag) ? null : Gedcom7Grammar.Child(Gedcom7Grammar.Root, node.Tag));
    }

    /// <summary>The structure that holds the last step's structure; every step on the way must name exactly one.</summary>
    public TypedNode? Parent(TypedNode record, IReadOnlyList<PathStep> path)
    {
        var at = record;
        foreach (var step in path.Take(path.Count - 1))
        {
            var found = Matching(at.Node, step);
            if (found.Count > 1) throw Refused($"{found.Count} {step.Tag} structures match; give the value of the one meant");
            if (found.Count == 0) return null;
            at = new TypedNode(found[0], StructureRules.TypeOf(at.Type, step.Tag, context));
        }
        return at;
    }

    public List<GedRecord> Matching(GedRecord parent, PathStep step) =>
        [.. parent.ChildrenByTag(step.Tag).Where(c => step.Value is null || c.FullValue() == state.Resolve(step.Value))];

    public void Write(GedRecord node, string? type, string value)
    {
        value = state.Resolve(value);
        if (type is not null) CheckPayload(node.Tag, type, value);
        bool pointer = type is null ? node.Value.StartsWith('@') && !node.Value.StartsWith("@@") || state.Doc.ByXref.ContainsKey(value)
                                    : PayloadCheck.PointerTarget(type) is not null;
        if (pointer && state.Doc.ByXref.ContainsKey(value) || value == GedRecord.VoidPointer) node.SetValue(value);
        else NodeBuilder.SetNoteText(node, value);
    }

    /// <summary>A new structure with the substructures given, which must include every one its type requires.</summary>
    public GedRecord Build(int level, string tag, string? type, string value, IReadOnlyList<SubStructure> substructures)
    {
        var node = NodeBuilder.NewNode(level, tag, "");
        Write(node, type, value);
        foreach (var sub in substructures)
        {
            var subType = StructureRules.TypeOf(type, sub.Tag, context);
            if (type is not null && subType is not null && !Gedcom7Grammar.CardinalityOf(type, subType).Many && node.FirstChild(sub.Tag) is not null)
                throw Refused($"{tag} takes one {sub.Tag}");
            NodeBuilder.Attach(node, Build(level + 1, sub.Tag, subType, sub.Value, []));
        }
        if (type is not null)
        {
            if (Gedcom7Grammar.RequiredTags(type).FirstOrDefault(t => node.FirstChild(t) is null) is { } missing)
                throw Refused($"{tag} requires {missing}; give it in substructures");
            if (value.Length == 0 && substructures.Count == 0) throw Refused($"{tag} needs a value or substructures");
        }
        return node;
    }

    public OpRefusedException Refused(string why) => new($"{context}: {why}");

    void CheckPayload(string tag, string type, string value)
    {
        if (PayloadCheck.Fault(type, value) is { } fault) throw Refused($"{tag} {fault}");
        if (PayloadCheck.PointerTarget(type) is { } target && value != GedRecord.VoidPointer
            && state.Doc.ByXref.GetValueOrDefault(value)?.Tag != target)
            throw Refused($"{tag} points to a {target} record, and \"{value}\" is not one in the file");
        if (value.Contains('\n') && !PayloadCheck.IsText(type)) throw Refused($"{tag} takes one line");
        if (tag is "NOTE" or "SNOTE" && PayloadCheck.IsText(type))
        {
            var errors = new List<string>();
            ProseXrefGuard.Check(context, tag, value, errors);
            if (errors.Count > 0) throw new OpRefusedException(errors[0]);
        }
    }
}
