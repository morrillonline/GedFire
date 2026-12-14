using GedCore.Apply;

namespace GedCore.Import;

/// <summary>
/// Brings an imported tree's media structures to GEDCOM 7 before it is checked: a media object embedded in a structure
/// becomes an <c>OBJE</c> record the structure points to, a 5.5 <c>FORM</c> beside <c>FILE</c> moves under it, a
/// <c>FILE</c> without a MIME type gets one from its format word or extension, and a 5.5 <c>TYPE</c> or 5.5.1 <c>MEDI</c>
/// becomes a GEDCOM 7 <c>MEDI</c>.
/// </summary>
internal static class SourceMediaNormalizer
{
    static readonly HashSet<string> Media = new(StringComparer.Ordinal)
    {
        "AUDIO", "BOOK", "CARD", "ELECTRONIC", "FICHE", "FILM", "MAGAZINE", "MANUSCRIPT", "MAP", "NEWSPAPER", "PHOTO",
        "TOMBSTONE", "VIDEO", "OTHER",
    };

    public static void Run(GedDocument doc)
    {
        var xrefs = new XrefAllocator(doc);
        var embedded = doc.Records.Where(r => r.Tag != "OBJE").SelectMany(EmbeddedObjects).ToList();
        foreach (var node in embedded)
            Extract(doc, node, xrefs.Next("M", "OBJE"));

        foreach (var obje in doc.Records.Where(r => r.Tag == "OBJE"))
            NormalizeObject(obje);
        doc.RebuildXrefIndex();
    }

    static IEnumerable<GedRecord> EmbeddedObjects(GedRecord node) =>
        node.Children.SelectMany(child =>
            child.Tag == "OBJE" && !child.IsPointerValue && child.FirstChild("FILE") is not null ? [child] : EmbeddedObjects(child));

    static void Extract(GedDocument doc, GedRecord node, string xref)
    {
        var record = new GedRecord(0, xref, "OBJE", "");
        foreach (var child in node.Children)
            NodeBuilder.Attach(record, NodeBuilder.Relevel(child, 1));
        NodeBuilder.InsertAfterLastOfKind(doc, "OBJE", record);

        var parent = node.Parent!;
        var pointer = NodeBuilder.NewNode(node.Level, "OBJE", xref);
        pointer.Parent = parent;
        parent.Children[parent.Children.IndexOf(node)] = pointer;
    }

    static void NormalizeObject(GedRecord obje)
    {
        var loose = obje.ChildrenByTag("FORM").ToList();
        foreach (var form in loose) obje.Children.Remove(form);
        foreach (var file in obje.ChildrenByTag("FILE"))
        {
            if (file.FirstChild("FORM") is null && loose.FirstOrDefault() is { } moved)
                NodeBuilder.Attach(file, NodeBuilder.Relevel(moved, file.Level + 1), at: 0);
            NormalizeForm(file);
        }
    }

    static void NormalizeForm(GedRecord file)
    {
        var form = file.FirstChild("FORM");
        if (form is null)
        {
            NodeBuilder.Attach(file, NodeBuilder.NewNode(file.Level + 1, "FORM", MediaTypes.For(null, file.FullValue())), at: 0);
            return;
        }
        if (!MediaTypes.IsMime(form.Value)) form.SetValue(MediaTypes.For(form.Value, file.FullValue()));
        foreach (var medium in form.Children.Where(c => c.Tag is "TYPE" or "MEDI").ToList())
            NormalizeMedium(medium);
    }

    // 5.5 calls it TYPE and 5.5.1 writes it in lower case; GEDCOM 7 names an enumerated MEDI, or OTHER with a PHRASE.
    static void NormalizeMedium(GedRecord medium)
    {
        string held = medium.Value.Trim();
        medium.Retag("MEDI");
        if (held.StartsWith('_')) return;
        string upper = held.ToUpperInvariant();
        if (Media.Contains(upper)) { medium.SetValue(upper); return; }
        medium.SetValue("OTHER");
        if (held.Length > 0 && medium.FirstChild("PHRASE") is null)
            NodeBuilder.Attach(medium, NodeBuilder.NewNode(medium.Level + 1, "PHRASE", held));
    }
}
