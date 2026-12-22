namespace GedFire.Gen;

internal static class Html
{
    /// <summary>Minimal encoding for text content (not attributes).</summary>
    public static string Escape(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    /// <summary>Encoding for attribute values: also escapes the quote that would terminate the attribute.</summary>
    public static string EscapeAttribute(string s) => Escape(s).Replace("\"", "&quot;");

    // Words ending in an abbreviation's period already close their sentence.
    public static string Closing(string text, string closing) => closing == "." && text.EndsWith('.') ? "" : closing;

    public static string LineBreaks(string text) => text.Replace("\r\n", "\n").Replace("\n", "<br>\r\n");
}
