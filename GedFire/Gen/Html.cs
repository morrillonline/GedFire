namespace GedFire.Gen;

internal static class Html
{
    /// <summary>Minimal encoding for text content (not attributes).</summary>
    public static string Escape(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    /// <summary>Encoding for attribute values: also escapes the quote that would terminate the attribute.</summary>
    public static string EscapeAttribute(string s) => Escape(s).Replace("\"", "&quot;");

    public static string LineBreaks(string text) => text.Replace("\r\n", "\n").Replace("\n", "<br>\r\n");
}
