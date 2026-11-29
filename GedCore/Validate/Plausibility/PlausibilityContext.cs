namespace GedCore.Validate.Plausibility;

/// <summary>What a rule needs to inspect: the document, record lookups and the run's scope and cancellation.</summary>
internal sealed class PlausibilityContext(
    GedDocument document, IReadOnlySet<string>? duplicateCheckScope, CancellationToken cancellationToken)
{
    public GedDocument Document { get; } = document;

    /// <summary>The people GEN301 treats as the query side; null means the whole document.</summary>
    public IReadOnlySet<string>? DuplicateCheckScope { get; } = duplicateCheckScope;

    public CancellationToken CancellationToken { get; } = cancellationToken;

    public IEnumerable<GedRecord> Individuals => Document.Records.Where(r => r.Tag == "INDI");

    public IEnumerable<GedRecord> Families => Document.Records.Where(r => r.Tag == "FAM");

    public GedRecord? FindIndividual(string? xref) => Find(xref, "INDI");

    public GedRecord? FindFamily(string? xref) => Find(xref, "FAM");

    GedRecord? Find(string? xref, string tag) =>
        xref is not null && xref != GedRecord.VoidPointer
        && Document.ByXref.TryGetValue(xref, out var record) && record.Tag == tag
            ? record
            : null;
}
