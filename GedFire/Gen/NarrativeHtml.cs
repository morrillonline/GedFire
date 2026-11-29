using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>Reduces a note's HTML to the inline formatting a page keeps.</summary>
internal static class NarrativeHtml
{
    // Inline formatting a note may keep; a nested block element is unwrapped to its content.
    static readonly HashSet<string> PortableTags = new(StringComparer.Ordinal)
    {
        "br", "b", "i", "u", "s", "sup", "sub",
    };

    /// <summary>
    /// The safe inner HTML of each of a note's paragraphs: a top-level p or div is a paragraph of its own,
    /// and the inline content between them forms another.
    /// </summary>
    public static List<string> Paragraphs(string html)
    {
        var paragraphs = new List<string>();
        var current = new StringBuilder();
        void Flush()
        {
            if (current.ToString().Trim().Length > 0) paragraphs.Add(current.ToString().Trim());
            current.Clear();
        }

        var body = new HtmlParser().ParseDocument(html).Body;
        foreach (var node in body?.ChildNodes ?? Enumerable.Empty<INode>())
        {
            if (node is IElement { LocalName: "p" or "div" } block)
            {
                Flush();
                foreach (var child in block.ChildNodes)
                    AppendSafe(child, current);
                Flush();
            }
            else
                AppendSafe(node, current);
        }
        Flush();
        return paragraphs;
    }

    static void AppendSafe(INode node, StringBuilder output)
    {
        if (node is IText text)
        {
            output.Append(Escape(text.Data));
            return;
        }

        if (node is not IElement element) return;
        string tag = element.LocalName.ToLowerInvariant();
        if (tag is "script" or "style") return;

        if (PortableTags.Contains(tag))
        {
            output.Append('<').Append(tag).Append('>');
            if (tag != "br")
            {
                foreach (var child in element.ChildNodes)
                    AppendSafe(child, output);
                output.Append("</").Append(tag).Append('>');
            }
            return;
        }

        foreach (var child in element.ChildNodes)
            AppendSafe(child, output);
    }
}
