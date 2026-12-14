using System.Security.Cryptography;
using GedCore.Apply;

namespace GedCore.Import;

/// <summary>
/// Places an imported tree's media files in the master's flat <c>media/</c> folder. A file whose bytes the folder (or this
/// run) already holds is reused under that name; any other gets a descriptive name, made unique by a numeric suffix.
/// Nothing is copied until <see cref="CopyPlanned"/>, and only files of the objects the import actually wrote.
/// </summary>
public sealed class MediaPlanner
{
    const int MaxStemLength = 60;

    readonly IImportMedia _media;
    readonly string _folder;
    readonly Dictionary<string, MediaPlacement> _byPayload = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> _nameByHash = new(StringComparer.Ordinal);
    readonly HashSet<string> _reserved = new(StringComparer.OrdinalIgnoreCase);
    readonly List<MediaPlacement> _used = [];
    Dictionary<long, List<string>>? _existingByLength;
    readonly Dictionary<string, string> _existingHashes = new(StringComparer.Ordinal);

    /// <param name="media">Where the source's files are read.</param>
    /// <param name="mediaFolder">The master's <c>media/</c> folder; it need not exist yet.</param>
    public MediaPlanner(IImportMedia media, string mediaFolder)
    {
        _media = media ?? throw new ArgumentNullException(nameof(media));
        _folder = Path.GetFullPath(mediaFolder);
    }

    /// <summary>Every file of the objects the import used, as placed; a file copied once and used again is reused the second time.</summary>
    public IReadOnlyList<ImportedMediaFile> Files
    {
        get
        {
            var copied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return [.. _used.Select(p => new ImportedMediaFile(p.Source, p.Destination, p.Outcome switch
            {
                MediaPlacement.Copy => copied.Add(p.Name!) ? "copied" : MediaPlacement.Reused,
                _ => p.Outcome,
            }))];
        }
    }

    /// <summary>Copies each file the import placed under a new name into the media folder, never replacing a file.</summary>
    public void CopyPlanned()
    {
        var copies = _used.Where(p => p.Outcome == MediaPlacement.Copy).DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (copies.Count == 0) return;
        Directory.CreateDirectory(_folder);
        foreach (var copy in copies)
        {
            using var source = _media.Open(copy.Source) ?? throw new FileNotFoundException($"media file vanished from the source: {copy.Source}");
            using var destination = new FileStream(Path.Combine(_folder, copy.Name!), FileMode.CreateNew, FileAccess.Write);
            source.CopyTo(destination);
        }
    }

    /// <summary>Where the file a source <c>FILE</c> payload names would go; the same payload is always placed alike.</summary>
    internal MediaPlacement Place(string payload, string? title)
    {
        if (_byPayload.TryGetValue(payload, out var placed)) return placed;
        return _byPayload[payload] = Decide(payload, title);
    }

    /// <summary>Records that an object the import wrote, or reused, holds this file.</summary>
    internal void Use(MediaPlacement placement)
    {
        if (!_used.Contains(placement)) _used.Add(placement);
    }

    MediaPlacement Decide(string payload, string? title)
    {
        if (MediaPaths.IsAbsoluteUrl(payload)) return new(payload, payload, MediaPlacement.Url, null);
        if (Fingerprint(payload) is not var (hash, length)) return new(payload, null, MediaPlacement.Missing, null);

        if (_nameByHash.TryGetValue(hash, out var planned)) return new(payload, Payload(planned), MediaPlacement.Copy, planned);
        if (ExistingWith(hash, length) is { } existing) return new(payload, Payload(existing), MediaPlacement.Reused, existing);

        string name = UniqueName(payload, title);
        _reserved.Add(name);
        _nameByHash[hash] = name;
        return new(payload, Payload(name), MediaPlacement.Copy, name);
    }

    static string Payload(string name) => MediaPaths.EscapeFilePath("media/" + name);

    (string Hash, long Length)? Fingerprint(string payload)
    {
        using var stream = _media.Open(payload);
        if (stream is null) return null;
        using var counted = new CountingStream(stream);
        string hash = Convert.ToHexString(SHA256.HashData(counted));
        return (hash, counted.Count);
    }

    string? ExistingWith(string hash, long length)
    {
        _existingByLength ??= Directory.Exists(_folder)
            ? Directory.EnumerateFiles(_folder).GroupBy(f => new FileInfo(f).Length).ToDictionary(g => g.Key, g => g.Order(StringComparer.Ordinal).ToList())
            : [];
        if (!_existingByLength.TryGetValue(length, out var sameLength)) return null;
        foreach (string path in sameLength)
        {
            if (!_existingHashes.TryGetValue(path, out var existing))
            {
                using var stream = File.OpenRead(path);
                _existingHashes[path] = existing = Convert.ToHexString(SHA256.HashData(stream));
            }
            if (existing == hash) return Path.GetFileName(path);
        }
        return null;
    }

    string UniqueName(string payload, string? title)
    {
        string original = MediaPaths.UnescapeFilePath(payload).Replace('\\', '/').Split('/')[^1];
        string extension = Path.GetExtension(original).ToLowerInvariant();
        string stem = Slug(title) is { Length: > 0 } fromTitle ? fromTitle
            : Slug(Path.GetFileNameWithoutExtension(original)) is { Length: > 0 } fromFile ? fromFile
            : "media";

        string name = stem + extension;
        for (int n = 2; _reserved.Contains(name) || File.Exists(Path.Combine(_folder, name)); n++)
            name = $"{stem}-{n}{extension}";
        return name;
    }

    static string Slug(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var chars = text.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        string slug = string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        return slug.Length <= MaxStemLength ? slug : slug[..MaxStemLength].TrimEnd('-');
    }

    sealed class CountingStream(Stream inner) : Stream
    {
        public long Count { get; private set; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = inner.Read(buffer, offset, count);
            Count += read;
            return read;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => Count; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

/// <summary>Where one source media file goes: its destination <c>FILE</c> payload (null when missing), and why.</summary>
internal sealed record MediaPlacement(string Source, string? Destination, string Outcome, string? Name)
{
    public const string Copy = "copy";
    public const string Reused = "reused";
    public const string Missing = "missing";
    public const string Url = "url";
}
