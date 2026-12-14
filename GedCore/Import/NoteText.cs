namespace GedCore.Import;

/// <summary>Note text as an import compares it: two notes are the same when their letters and digits agree, ignoring case.</summary>
internal static class NoteText
{
    public static string Fold(string text) =>
        string.Concat(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant));
}
