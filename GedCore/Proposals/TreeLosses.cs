using GedCore.Apply;

namespace GedCore.Proposals;

/// <summary>What became of one citation of a removed or changed structure.</summary>
public sealed record CitationFate(string Source, string Was, string Fate);

/// <summary>
/// Something the tree holds that a changeset removes or changes: the record, the structure as it is and as it will be
/// (null when removed), and each citation on it.
/// </summary>
public sealed record TreeLoss(string Record, string Tag, string Now, string? After, IReadOnlyList<CitationFate> Citations)
{
    /// <summary>The records the removed or replaced structure points to.</summary>
    public IReadOnlyList<string> Pointers { get; init; } = [];
}

/// <summary>Everything one document holds that another, the same tree after a changeset, no longer holds as it was.</summary>
public static class TreeLosses
{
    static readonly HashSet<string> Links = new(StringComparer.Ordinal) { "HUSB", "WIFE", "CHIL", "FAMS", "FAMC" };

    /// <summary>What a run removes or changes. A merged record is listed once, and what its survivor still carries is not a loss.</summary>
    public static IReadOnlyList<TreeLoss> Of(ApplyResult run)
    {
        if (run.Before is null || run.After is null) return [];
        var merged = run.Merges.Select(m => new TreeLoss(
            m.Duplicate, run.After.ByXref.GetValueOrDefault(m.Survivor)?.Tag ?? "INDI", "a record of its own", $"merged into {m.Survivor}", []));
        var survivors = run.Merges.Select(m => m.Survivor).ToHashSet(StringComparer.Ordinal);
        return [.. merged, .. Between(run.Before, run.After, survivors)];
    }

    public static IReadOnlyList<TreeLoss> Between(GedDocument before, GedDocument after) =>
        Between(before, after, new HashSet<string>());

    // A merge survivor's earlier self holds both records, so what two of its structures shared is now written once.
    static List<TreeLoss> Between(GedDocument before, GedDocument after, IReadOnlySet<string> survivors)
    {
        var losses = new List<TreeLoss>();
        foreach (var held in before.Records.Where(r => r.Xref is not null))
        {
            after.ByXref.TryGetValue(held.Xref!, out var kept);
            if (kept is null)
            {
                losses.AddRange(Structures(held).Select(s => Loss(held.Xref!, s, null, after)).DefaultIfEmpty(
                    new TreeLoss(held.Xref!, held.Tag, $"{held.Tag} record", null, [])));
                continue;
            }
            if (held.FullValue() != kept.FullValue())
                losses.Add(new TreeLoss(held.Xref!, held.Tag, $"{held.Tag} {held.FullValue()}", $"{held.Tag} {kept.FullValue()}", []));
            losses.AddRange(Changed(held, kept, survivors.Contains(held.Xref!)).Select(c => Loss(held.Xref!, c.Was, c.Is, after)));
        }
        return losses;
    }

    static IEnumerable<GedRecord> Structures(GedRecord record) => record.Children.Where(c => c.Tag is not ("CHAN" or "CREA"));

    // Each held structure the new record does not carry whole, paired with what takes its place.
    static IEnumerable<(GedRecord Was, GedRecord? Is)> Changed(GedRecord held, GedRecord kept, bool combined)
    {
        var open = Structures(kept).ToList();
        var lost = new List<GedRecord>();
        foreach (var was in Structures(held).Where(was => !combined || !Structures(kept).Any(s => s.Tag == was.Tag && Holds(s, was))))
            if (!Take(open, open.FirstOrDefault(s => Lines(s).Order().SequenceEqual(Lines(was).Order())))) lost.Add(was);

        // A structure that only gained something is neither removed nor changed.
        var changed = lost.Where(was => !Take(open, open.FirstOrDefault(s => s.Tag == was.Tag && Holds(s, was)))).ToList();
        foreach (var was in changed)
        {
            var successor = Links.Contains(was.Tag) ? null
                : open.Where(s => s.Tag == was.Tag).MaxBy(s => Lines(s).Intersect(Lines(was)).Count());
            Take(open, successor);
            yield return (was, successor);
        }
    }

    static bool Take(List<GedRecord> open, GedRecord? structure) => structure is not null && open.Remove(structure);

    static bool Holds(GedRecord later, GedRecord earlier)
    {
        var lines = Lines(later).ToList();
        return Lines(earlier).All(lines.Remove);
    }

    // Every line of a structure as its path and value, so two structures compare whatever their order.
    static IEnumerable<string> Lines(GedRecord node, string path = "")
    {
        string here = $"{path}/{node.Tag} {node.FullValue()}";
        return node.Children.SelectMany(c => Lines(c, here)).Prepend(here);
    }

    static TreeLoss Loss(string record, GedRecord was, GedRecord? now, GedDocument after) => new(
        record, was.Tag, Text(was), now is null ? null : Text(now),
        [.. Citations(was).Select(c => new CitationFate(c.Value, CitationText(c), Fate(record, c, now, after)))])
    {
        Pointers = was.IsPointerValue ? [was.Value] : [],
    };

    static string Fate(string record, GedRecord citation, GedRecord? successor, GedDocument after)
    {
        var there = successor is null ? [] : Citations(successor).ToList();
        if (there.Any(c => Same(c, citation))) return "stays";
        if (there.FirstOrDefault(c => SamePage(c, citation)) is { } revised) return $"stays, changed to {CitationText(revised)}";
        var homes = after.Records.Where(r => r.Xref is not null)
            .SelectMany(r => Structures(r).Where(s => Citations(s).Any(c => Same(c, citation))).Select(s => (r.Xref, s.Tag)))
            .OrderBy(home => home.Xref != record)
            .ToList();
        return homes.Count == 0 ? "deleted" : $"also on {string.Join(", ", homes.Take(3).Select(h => $"{h.Tag} of {h.Xref}"))}";
    }

    static IEnumerable<GedRecord> Citations(GedRecord node) =>
        node.Tag == "SOUR" && node.Level > 0 && node.IsPointerValue ? [node] : node.Children.SelectMany(Citations);

    static bool SamePage(GedRecord a, GedRecord b) => a.Value == b.Value && a.FirstChild("PAGE")?.FullValue() == b.FirstChild("PAGE")?.FullValue();

    static bool Same(GedRecord a, GedRecord b) => a.Value == b.Value && Lines(a).Order().SequenceEqual(Lines(b).Order());

    static string CitationText(GedRecord citation) =>
        string.Join(", ", citation.Children.Select(Text).Prepend(citation.Value));

    // A structure on one line, without its citations: "BIRT: DATE 1846; PLAC Salem".
    static string Text(GedRecord node)
    {
        string head = node.FullValue() is { Length: > 0 } value ? $"{node.Tag} {value}" : node.Tag;
        var parts = node.Children.Where(c => c.Tag != "SOUR" || !c.IsPointerValue).Select(Text).ToList();
        return parts.Count == 0 ? head : $"{head} ({string.Join("; ", parts)})";
    }
}
