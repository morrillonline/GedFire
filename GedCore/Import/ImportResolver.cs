using GedCore.Apply;

namespace GedCore.Import;

/// <summary>
/// Maps the source's xrefs to the master's. People and families are mapped up front from correlation; a source,
/// shared note, media object or repository is found in the master when it already holds the same one (a source by
/// title, author and publication, a note by its folded text, a media object by its placed files, a repository by
/// name), and otherwise imported the first time a written structure points to it. A pointer to anything left out
/// maps to null, and the structure holding it is not written.
/// </summary>
internal sealed class ImportResolver(MergeContext context, MediaPlanner media)
{
    readonly Dictionary<string, string?> _mapped = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> _imported = new(StringComparer.Ordinal);
    Dictionary<string, string>? _sources, _notes, _media, _repositories;

    public void Map(string sourceXref, string? masterXref) => _mapped[sourceXref] = masterXref;

    /// <summary>The master record a source pointer names, without importing anything; null when there is none yet.</summary>
    public string? Find(string sourceXref)
    {
        if (_mapped.TryGetValue(sourceXref, out var mapped)) return mapped;
        if (_imported.TryGetValue(sourceXref, out var imported)) return imported;
        if (context.SourceRecord(sourceXref) is not { } record) return null;
        BuildIndexes();
        return Key(record, fromSource: true) is { } key ? Index(record.Tag)?.GetValueOrDefault(key) : null;
    }

    /// <summary>The master record a source pointer names, importing the record when the master has none.</summary>
    public string? Resolve(string sourceXref)
    {
        var record = context.SourceRecord(sourceXref);
        if (Find(sourceXref) is { } found)
        {
            if (record?.Tag == "OBJE") UseFiles(record);
            return found;
        }
        return record?.Tag is "SOUR" or "SNOTE" or "OBJE" or "REPO" ? Import(record) : null;
    }

    /// <summary>A copy of <paramref name="node"/> at <paramref name="level"/> with every pointer mapped; null when a pointer maps to nothing.</summary>
    public GedRecord? Copy(GedRecord node, int level)
    {
        string value = node.Value;
        if (IsReference(node))
        {
            if (Resolve(node.Value) is not { } mapped) return null;
            value = mapped;
        }

        var copy = new GedRecord(level, null, node.Tag, value);
        if (node.Tag.StartsWith('_')) context.ExtensionTags.Add(node.Tag);
        foreach (var child in node.Children)
            if (Copy(child, level + 1) is { } copied) NodeBuilder.Attach(copy, copied);
        return copy;
    }

    /// <summary>A copy of a whole source record under <paramref name="xref"/>, without its change date.</summary>
    public GedRecord CopyRecord(GedRecord source, string xref)
    {
        var copy = new GedRecord(0, xref, source.Tag, source.Value);
        foreach (var child in source.Children.Where(c => c.Tag != "CHAN"))
            if (Copy(child, 1) is { } copied) NodeBuilder.Attach(copy, copied);
        if (source.Tag is "INDI" or "FAM" && copy.FirstChild("UID") is null)
            NodeBuilder.Attach(copy, NodeBuilder.NewNode(1, "UID", Guid.NewGuid().ToString()));
        return copy;
    }

    /// <summary>True when a master structure holds exactly what a source one does, pointers compared after mapping.</summary>
    public bool SameStructure(GedRecord master, GedRecord source) =>
        master.Tag == source.Tag
        && (IsReference(source) ? Find(source.Value) == master.Value : master.Value == source.Value)
        && master.Children.Count == source.Children.Count
        && master.Children.Zip(source.Children).All(pair => SameStructure(pair.First, pair.Second));

    static bool IsReference(GedRecord node) => node.IsPointerValue && !node.IsVoidPointer;

    string Import(GedRecord record)
    {
        var (prefix, tag) = record.Tag switch
        {
            "SOUR" => ("S", "SOUR"),
            "SNOTE" => ("N", "SNOTE"),
            "OBJE" => ("M", "OBJE"),
            _ => ("R", "REPO"),
        };
        string xref = context.Xrefs.Next(prefix, tag);
        _imported[record.Xref!] = xref;   // before the copy, so a pointer cycle resolves

        var copy = CopyRecord(record, xref);
        if (tag == "OBJE") PlaceFiles(record, copy);
        context.AddRecord(copy);
        if (Key(copy, fromSource: false) is { } key) Index(tag)!.TryAdd(key, xref);

        if (tag == "SOUR")
        {
            context.CreatedSources.Add(xref);
            context.Report.SourcesAdded++;
        }
        if (tag == "OBJE") context.Report.MediaObjectsAdded++;
        return xref;
    }

    // A file found in the source is rewritten to its place in media/; a missing one keeps the path the source gave.
    void PlaceFiles(GedRecord source, GedRecord copy)
    {
        foreach (var (file, placement) in copy.ChildrenByTag("FILE").Zip(Placements(source)))
        {
            media.Use(placement);
            if (placement.Destination is { } destination) file.SetValue(destination);
        }
    }

    void UseFiles(GedRecord source)
    {
        foreach (var placement in Placements(source)) media.Use(placement);
    }

    IEnumerable<MediaPlacement> Placements(GedRecord obje) =>
        obje.ChildrenByTag("FILE").Select(f => media.Place(f.FullValue(), f.FirstChild("TITL")?.FullValue() ?? obje.FirstChild("TITL")?.FullValue()));

    // What makes two records of a kind the same one. A source media object is keyed by where its files will be placed.
    string? Key(GedRecord record, bool fromSource) => record.Tag switch
    {
        "SOUR" when record.FirstChild("TITL")?.FullValue() is { Length: > 0 } => SourceMatcher.Key(record),
        "SNOTE" when NoteText.Fold(record.FullValue()) is { Length: > 0 } folded => folded,
        "OBJE" when record.ChildrenByTag("FILE").Any() => string.Join('\u001f', fromSource
            ? Placements(record).Select(p => p.Destination ?? p.Source)
            : record.ChildrenByTag("FILE").Select(f => f.FullValue())),
        "REPO" when NoteText.Fold(record.FirstChild("NAME")?.FullValue() ?? "") is { Length: > 0 } name => name,
        _ => null,
    };

    Dictionary<string, string>? Index(string tag) => tag switch
    {
        "SOUR" => _sources,
        "SNOTE" => _notes,
        "OBJE" => _media,
        "REPO" => _repositories,
        _ => null,
    };

    void BuildIndexes()
    {
        if (_sources is not null) return;
        _sources = []; _notes = []; _media = []; _repositories = [];
        foreach (var record in context.Master.Records.Where(r => r.Xref is not null))
            if (Index(record.Tag) is { } index && Key(record, fromSource: false) is { } key)
                index.TryAdd(key, record.Xref!);
    }
}
