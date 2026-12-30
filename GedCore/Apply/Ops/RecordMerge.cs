namespace GedCore.Apply;

/// <summary>What merging two records of either kind takes: comparing facts, applying resolutions and moving pointers.</summary>
internal static class RecordMerge
{
    static readonly HashSet<string> Attachments = ["SOUR", "NOTE", "SNOTE", "OBJE"];

    public static bool IsAttachment(string tag) => Attachments.Contains(tag);

    /// <summary>Attaches <paramref name="node"/> unless the holder already has one exactly like it.</summary>
    public static bool Union(GedRecord holder, GedRecord node)
    {
        if (holder.ChildrenByTag(node.Tag).Any(held => SameStructure(held, node))) return false;
        NodeBuilder.Attach(holder, node);
        return true;
    }

    /// <summary>Moves the citations, notes and media of one statement of a fact to another.</summary>
    public static bool UnionAttachments(GedRecord kept, GedRecord dropped) =>
        dropped.Children.Where(c => IsAttachment(c.Tag)).ToList().Count(c => Union(kept, c)) > 0;

    static bool SameStructure(GedRecord a, GedRecord b) =>
        a.Tag == b.Tag && a.Value == b.Value && a.Children.Count == b.Children.Count
        && a.Children.Zip(b.Children).All(pair => SameStructure(pair.First, pair.Second));

    public static bool SameFact(GedRecord a, GedRecord b) =>
        a.Value == b.Value
        && a.FirstChild("DATE")?.Value == b.FirstChild("DATE")?.Value
        && a.FirstChild("PLAC")?.Value == b.FirstChild("PLAC")?.Value
        && a.FirstChild("TYPE")?.Value == b.FirstChild("TYPE")?.Value;

    public static void ResolutionSourcesValid(
        ResolutionContext ctx, string context, IReadOnlyList<MergeFactResolution> facts, List<string> errors)
    {
        foreach (var resolution in facts.Where(r => r.Keep is not ("survivor" or "duplicate")))
            OpChecks.RejectNonFactTag($"{context}: resolution", resolution.Fact, errors);
        foreach (var resolution in facts)
            foreach (var citation in resolution.Citations)
            {
                if (OpChecks.RejectVoid($"{context}: {resolution.Fact} resolution", citation.Source, errors)) continue;
                if (!ctx.Known(citation.Source))
                    errors.Add($"{context}: {resolution.Fact} resolution citation source {citation.Source} unknown");
            }
    }

    public static void ApplyResolution(
        ApplyState state, GedRecord survivor, GedRecord duplicate, MergeFactResolution resolution, List<string> changes)
    {
        string tag = resolution.Fact;
        var duplicateNodes = duplicate.ChildrenByTag(tag).ToList();
        var replaced = survivor.ChildrenByTag(tag).Concat(duplicateNodes).ToList();
        foreach (var node in duplicateNodes) duplicate.Children.Remove(node);

        switch (resolution.Keep)
        {
            case "survivor":
                changes.Add($"{tag}: kept survivor's value");
                break;

            case "duplicate":
                RemoveAll(survivor, tag);
                foreach (var node in duplicateNodes)
                    PlaceFact(survivor, tag, NodeBuilder.Relevel(node, survivor.Level + 1));
                changes.Add($"{tag}: kept {duplicate.Xref}'s value");
                break;

            default:   // "value" — an explicit merged value, replacing both sides
                RemoveAll(survivor, tag);
                PlaceFact(survivor, tag,
                    NodeBuilder.EventNode(survivor.Level + 1, tag, resolution.Value, [], resolution.Substructures));
                changes.Add($"{tag}: set explicit merged value");
                break;
        }

        var kept = survivor.ChildrenByTag(tag).ToList();
        // A statement dropped in favour of one saying the same thing is still its evidence.
        foreach (var node in replaced.Except(kept))
            if (kept.FirstOrDefault(k => SameFact(k, node)) is { } same)
                UnionAttachments(same, node);
        foreach (var node in kept)
            foreach (var citation in resolution.Citations)
                Union(node, NodeBuilder.CitationNode(node.Level + 1, citation));

        state.Mutated();
        state.Touch(survivor);
    }

    /// <summary>Points every pointer to <paramref name="from"/> at <paramref name="to"/>, returning how many moved.</summary>
    public static int Redirect(ApplyState state, string from, string to)
    {
        int count = state.Doc.Records.Sum(record => Redirect(state, record, from, to));
        if (count > 0) DropRepeatedLinks(state.Doc, to);
        return count;
    }

    static int Redirect(ApplyState state, GedRecord node, string from, string to)
    {
        int count = 0;
        foreach (var child in node.Children)
        {
            if (child.Value == from)
            {
                child.SetValue(to);
                state.Touch(child);
                count++;
            }
            count += Redirect(state, child, from, to);
        }
        return count;
    }

    // A record that pointed at both halves of a merge would otherwise hold the same link twice.
    static void DropRepeatedLinks(GedDocument doc, string xref)
    {
        foreach (var record in doc.Records)
            foreach (string tag in new[] { "CHIL", "FAMS", "FAMC" })
                foreach (var repeat in record.Children.Where(c => c.Tag == tag && c.Value == xref).Skip(1).ToList())
                    record.Children.Remove(repeat);
    }

    static void RemoveAll(GedRecord record, string tag)
    {
        foreach (var node in record.ChildrenByTag(tag).ToList())
            record.Children.Remove(node);
    }

    // File convention: NAME leads every INDI record; other facts follow the usual layout.
    static void PlaceFact(GedRecord survivor, string tag, GedRecord node)
    {
        if (tag == "NAME") NodeBuilder.Attach(survivor, node, at: 0);
        else NodeBuilder.InsertFact(survivor, node);
    }
}
