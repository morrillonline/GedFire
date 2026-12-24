using System.Text.RegularExpressions;

namespace GedCore;

/// <summary>The NOTE createOrUpdateSource writes on a source: its title, publication facts and web address.</summary>
public static partial class ComposedSourceNote
{
    public static string Compose(string title, string? publication, string? url)
    {
        string note = string.IsNullOrEmpty(publication) ? title : $"{title} ({publication})";
        if (!string.IsNullOrEmpty(url)) note += $", online at {url}";
        return note + ".";
    }

    /// <summary>True when <paramref name="note"/> only restates the source's fields, with or without an access date.</summary>
    public static bool Restates(string note, string title, string? publication) =>
        AccessDate().Replace(note, "") == Compose(title, publication, SourceNoteUrl.Find(note));

    // Earlier composed notes ended "(accessed <date>)."
    [GeneratedRegex(@" \(accessed [^)]+\)(?=\.$)")]
    private static partial Regex AccessDate();
}
