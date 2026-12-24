using System.Text.RegularExpressions;
using GedCore.Validate.Evidence;

namespace GedCore;

/// <summary>A citation page that says again what its source record already prints.</summary>
public static partial class RepeatedSourceInPage
{
    // A shorter title ("Deeds") is as likely to be part of a locator as a repeat.
    const int FewestTitleWords = 3;

    /// <summary>Why <paramref name="page"/> repeats the source, or null when it does not.</summary>
    public static string? Fault(string page, string? title, string? author)
    {
        string[] words = [.. CitedText.Words(Url().Replace(page, " "))];
        string[] authorWords = [.. CitedText.Words(author)];
        string[] titleWords = [.. CitedText.Words(title)];
        if (authorWords.Length > 0 && words.AsSpan().StartsWith(authorWords)) return Say("begins with the source's author", author!);
        if (titleWords.Length >= FewestTitleWords && words.AsSpan().IndexOf(titleWords) >= 0) return Say("contains the source's title", title!);
        return null;

        static string Say(string how, string repeated) => $"{how}, \"{repeated}\"; give only where in the source to look";
    }

    [GeneratedRegex(@"\S*(://|www\.)\S*", RegexOptions.IgnoreCase)]
    private static partial Regex Url();
}
