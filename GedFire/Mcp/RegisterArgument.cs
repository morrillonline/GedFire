using System.Text;
using System.Text.Json;
using GedFire.Gen;

namespace GedFire.Mcp;

/// <summary>What register: true asks of get_record: where to write the family's Register document, and whose sketch it is.</summary>
sealed record RegisterRequest(string? FullPath, bool Replace, string? Subject);

/// <summary>
/// get_record's register, registerPath, registerSubject and overwrite. Without registerPath the document goes to
/// &lt;temp&gt;/gedfire/register/&lt;GEDCOM name&gt;-&lt;family xref&gt;.html, replacing an earlier one; registerPath
/// follows the reportPath rules, for an .html file.
/// </summary>
static class RegisterArgument
{
    public const string Name = "register";
    public const string PathName = "registerPath";
    public const string SubjectName = "registerSubject";
    public const string Extension = ".html";

    /// <summary>True with <paramref name="request"/> null when register is not true; false with an error naming the argument.</summary>
    public static bool TryRead(
        JsonElement register, JsonElement registerPath, JsonElement registerSubject, JsonElement overwrite, ToolPaths paths,
        out RegisterRequest? request, out string? error)
    {
        request = null;
        if (!ToolArguments.TryReadOptionalBool(register, Name, out bool wanted, out error)
            || !ToolArguments.TryReadOptionalString(registerPath, PathName, out string? path, out error)
            || !ToolArguments.TryReadOptionalString(registerSubject, SubjectName, out string? subject, out error)
            || !ToolArguments.TryReadOptionalBool(overwrite, "overwrite", out bool replace, out error))
            return false;

        if (!wanted)
        {
            string? stray = path is not null ? PathName : subject is not null ? SubjectName : overwrite.ValueKind is JsonValueKind.True or JsonValueKind.False ? "overwrite" : null;
            if (stray is not null) error = $"{stray} needs {Name}: true: it applies to the family's Register document.";
            return error is null;
        }
        if (path is null)
        {
            request = new RegisterRequest(null, true, subject?.Trim());
            return true;
        }

        if (!paths.TryWrite(path, PathName, out string fullPath, out error, Extension)) return false;
        if (!Directory.Exists(Path.GetDirectoryName(fullPath)))
            error = $"{PathName} {fullPath}: its folder does not exist.";
        else if (File.Exists(fullPath) && !replace)
            error = $"{PathName} {fullPath} already exists; pass overwrite: true to replace it.";
        if (error is not null) return false;

        request = new RegisterRequest(fullPath, replace, subject?.Trim());
        return true;
    }

    /// <summary>Where a Register document goes when no registerPath is given: a folder of GedFire's own in the system's temp folder.</summary>
    public static string DefaultPath(string gedcomPath, string familyXref)
    {
        string family = string.Concat(familyXref.Trim('@').Select(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_'));
        return Path.Combine(Path.GetTempPath(), "gedfire", "register", $"{Path.GetFileNameWithoutExtension(gedcomPath)}-{family}{Extension}");
    }

    /// <summary>Writes the family's Register document; the full path written, or null with the reason.</summary>
    public static string? TryWrite(RegisterRequest request, string gedcomPath, GedFamily family, GedIndividual subject, out string? error)
    {
        string fullPath = request.FullPath ?? DefaultPath(gedcomPath, family.Xref);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"Could not create the folder for {fullPath}: {ex.Message}";
            return null;
        }
        return ChangesetFileWriter.TryWrite(fullPath, new UTF8Encoding(false).GetBytes(RegisterDocument.Write(family, subject)), request.Replace, out error);
    }
}
