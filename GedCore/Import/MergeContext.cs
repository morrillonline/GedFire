using GedCore.Apply;

namespace GedCore.Import;

/// <summary>The state one import run threads through its parts: both documents, what it reports, and what it has written.</summary>
internal sealed class MergeContext(GedDocument master, GedDocument source, ImportReport report)
{
    readonly Dictionary<string, GedRecord> _added = new(StringComparer.Ordinal);

    public GedDocument Master { get; } = master;
    public GedDocument Source { get; } = source;
    public ImportReport Report { get; } = report;
    public XrefAllocator Xrefs { get; } = new(master);

    /// <summary>Signed record-count changes by record tag, for the output verification.</summary>
    public Dictionary<string, int> Deltas { get; } = new(StringComparer.Ordinal);

    public int Mutations { get; private set; }

    /// <summary>Sources this run created, each created because a structure cites it.</summary>
    public HashSet<string> CreatedSources { get; } = new(StringComparer.Ordinal);

    /// <summary>Extension tags in the structures this run wrote, to be declared in HEAD.SCHMA.</summary>
    public SortedSet<string> ExtensionTags { get; } = new(StringComparer.Ordinal);

    public void Mutated() => Mutations++;

    public void AddRecord(GedRecord record)
    {
        NodeBuilder.InsertAfterLastOfKind(Master, record.Tag, record);
        _added[record.Xref!] = record;
        Deltas[record.Tag] = Deltas.GetValueOrDefault(record.Tag) + 1;
        Mutated();
    }

    /// <summary>A master record by xref, including one this run added.</summary>
    public GedRecord? MasterRecord(string xref) => Master.ByXref.GetValueOrDefault(xref) ?? _added.GetValueOrDefault(xref);

    public GedRecord? SourceRecord(string xref) => Source.ByXref.GetValueOrDefault(xref);
}
