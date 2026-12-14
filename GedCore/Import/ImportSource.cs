using GedCore.Ged70;
using GedCore.Gedzip;

namespace GedCore.Import;

/// <summary>
/// A tree to import, read wholly in memory: a GEDCOM 5.5 or 7 file, or a GEDZIP archive. The dataset is upgraded to
/// GEDCOM 7 and its media structures normalized; nothing is written beside the source.
/// </summary>
public sealed class ImportSource : IDisposable
{
    readonly IDisposable? _owned;

    ImportSource(GedDocument document, IImportMedia media, IDisposable? owned)
    {
        Document = document;
        Media = media;
        _owned = owned;
    }

    /// <summary>The source dataset as GEDCOM 7.</summary>
    public GedDocument Document { get; }

    public IImportMedia Media { get; }

    /// <summary>Opens a <c>.ged</c>, <c>.gdz</c> or <c>.gedzip</c> file. Throws <see cref="FormatException"/> for any other kind.</summary>
    public static ImportSource Open(string path)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is ".gdz" or ".gedzip")
        {
            var package = GedzipReader.Open(path);
            try
            {
                return new ImportSource(Prepare(package.Document), new GedzipImportMedia(package), package);
            }
            catch
            {
                package.Dispose();
                throw;
            }
        }
        if (extension == ".ged")
            return Read(new MemoryStream(GedReader.ReadAllBytes(path)), new FolderImportMedia(Path.GetDirectoryName(Path.GetFullPath(path))!));
        throw new FormatException($"{path}: an import source must be a .ged, .gdz or .gedzip file.");
    }

    /// <summary>Reads a GEDCOM dataset from <paramref name="gedcom"/>, its media held by <paramref name="media"/>.</summary>
    public static ImportSource Read(Stream gedcom, IImportMedia media)
    {
        using var buffer = new MemoryStream();
        gedcom.CopyTo(buffer);
        return new ImportSource(Prepare(GedReader.Read(buffer.ToArray())), media, null);
    }

    // Written and read back as GEDCOM 7, so the document holds exactly what a master would after the import.
    static GedDocument Prepare(GedDocument document)
    {
        if (!(document.Version?.StartsWith('7') ?? false)) Ged70Upgrader.UpgradeInPlace(document);
        SourceMediaNormalizer.Run(document);
        using var ged70 = new MemoryStream();
        Ged70Formatter.Write(document, ged70);
        ged70.Position = 0;
        return Ged70Parser.Read(ged70);
    }

    public void Dispose() => _owned?.Dispose();
}
