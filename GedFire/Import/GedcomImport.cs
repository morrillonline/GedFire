using GedCore;
using GedCore.Apply;
using GedCore.Ged70;
using GedCore.Import;
using GedCore.Validate;

namespace GedFire.Import;

/// <summary>What to import, into which master, and whether to write.</summary>
/// <param name="MediaFolder">The master's <c>media/</c> folder, where imported files are copied.</param>
public sealed record ImportRequest(string SourcePath, string MasterPath, string MediaFolder, bool DryRun);

/// <summary>How an import went: the source's own conformance findings, and the merge's report when it got that far.</summary>
public sealed record ImportRun(
    bool Success, bool Written, IReadOnlyList<string> Errors, IReadOnlyList<GedDiagnostic> SourceDiagnostics, ImportReport? Report);

// ---------------------------------------------------------------------------
// Imports a GEDCOM or GEDZIP into the master in one call. The source is read
// and upgraded in memory and must pass the conformance checks with no Error
// before anything else happens. A real run holds the master's write lock from
// its read through the replacement, as apply does; media files are copied
// just before the replacement, so the master never names a file not yet there.
// A dry run copies and writes nothing.
// ---------------------------------------------------------------------------

public sealed class GedcomImport(PersonCorrelator correlator)
{
    public ImportRun Run(ImportRequest request, CancellationToken cancellationToken = default)
    {
        using var source = ImportSource.Open(request.SourcePath);
        var diagnostics = ConformanceChecker.Check(source.Document, cancellationToken);
        var errors = diagnostics.Where(d => d.Severity == GedDiagnosticSeverity.Error).ToList();
        if (errors.Count > 0)
            return new ImportRun(false, false,
                [.. errors.Select(d => $"source conformance error: {d.Code} {d.Xref} {d.Tag}: {d.Message}")], diagnostics, null);

        var media = new MediaPlanner(source.Media, request.MediaFolder);
        if (request.DryRun)
        {
            var preview = Merge(GedReader.ReadAllBytes(request.MasterPath), source, media, cancellationToken);
            return new ImportRun(preview.Success, false, preview.Errors, diagnostics, preview.Report);
        }

        using var file = LockedGedcomFile.Open(request.MasterPath, cancellationToken);
        var outcome = Merge(file.ReadAllBytes(), source, media, cancellationToken);
        if (outcome.OutputBytes is not { } bytes) return new ImportRun(outcome.Success, false, outcome.Errors, diagnostics, outcome.Report);

        media.CopyPlanned();
        file.Replace(bytes);
        return new ImportRun(true, true, [], diagnostics, outcome.Report);
    }

    ImportOutcome Merge(byte[] masterBytes, ImportSource source, MediaPlanner media, CancellationToken cancellationToken)
    {
        var master = Ged70Parser.Read(new MemoryStream(masterBytes));
        var people = correlator.Correlate(master, source.Document, cancellationToken);
        return GedcomMerger.Merge(masterBytes, source.Document, people, media, cancellationToken);
    }
}
