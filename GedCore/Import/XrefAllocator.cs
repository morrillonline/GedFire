using GedCore.Apply;

namespace GedCore.Import;

/// <summary>
/// Hands out new xrefs for one run, continuing each prefix's numbering from the document's own records the way
/// <see cref="XrefMinter"/> starts it, without rescanning the document for every record added.
/// </summary>
internal sealed class XrefAllocator(GedDocument doc)
{
    readonly Dictionary<string, (long Next, int Width)> _next = new(StringComparer.Ordinal);
    readonly HashSet<string> _issued = new(StringComparer.Ordinal);

    public string Next(string prefix, string tag)
    {
        if (!_next.TryGetValue(prefix, out var state))
        {
            string first = XrefMinter.MintNext(doc.Records.Where(r => r.Tag == tag).Select(r => r.Xref ?? ""), prefix);
            string digits = first[(prefix.Length + 1)..^1];
            state = (long.Parse(digits), digits.Length);
        }

        string xref;
        do
        {
            xref = $"@{prefix}{state.Next.ToString().PadLeft(state.Width, '0')}@";
            state.Next++;
        }
        while (doc.ByXref.ContainsKey(xref) || !_issued.Add(xref));
        _next[prefix] = state;
        return xref;
    }
}
