namespace GedCore.Import;

/// <summary>The MIME type a GEDCOM 7 <c>FORM</c> requires, read from a file's extension or a GEDCOM 5.5 format word.</summary>
internal static class MediaTypes
{
    public const string Unknown = "application/octet-stream";

    static readonly Dictionary<string, string> ByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        ["jpg"] = "image/jpeg", ["jpeg"] = "image/jpeg", ["png"] = "image/png", ["gif"] = "image/gif",
        ["bmp"] = "image/bmp", ["tif"] = "image/tiff", ["tiff"] = "image/tiff", ["webp"] = "image/webp",
        ["heic"] = "image/heic", ["svg"] = "image/svg+xml", ["pdf"] = "application/pdf", ["txt"] = "text/plain",
        ["htm"] = "text/html", ["html"] = "text/html", ["rtf"] = "application/rtf", ["doc"] = "application/msword",
        ["docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ["mp3"] = "audio/mpeg", ["wav"] = "audio/wav", ["mp4"] = "video/mp4", ["mov"] = "video/quicktime",
        ["avi"] = "video/x-msvideo",
    };

    public static bool IsMime(string value) => value.Contains('/');

    /// <summary>The type of a 5.5 format word such as "jpg", else of the file's extension, else <see cref="Unknown"/>.</summary>
    public static string For(string? formatWord, string filePath) =>
        Lookup(formatWord) ?? Lookup(Path.GetExtension(filePath).TrimStart('.')) ?? Unknown;

    static string? Lookup(string? key) => key is { Length: > 0 } && ByExtension.TryGetValue(key, out var type) ? type : null;
}
