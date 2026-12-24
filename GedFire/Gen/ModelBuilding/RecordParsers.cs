using GedCore;

namespace GedFire.Gen.ModelBuilding;

/// <summary>Reads the level-0 SOUR and OBJE records, which hold no pointers of their own to resolve.</summary>
internal static class RecordParsers
{
    public static GedSourceRecord ParseSource(GedRecord rec)
    {
        var src = new GedSourceRecord { Xref = rec.Xref ?? "" };
        foreach (var child in rec.Children)
        {
            switch (child.Tag)
            {
                case "AUTH": src.Author      = child.Value; break;
                case "TITL": src.Title       = child.FullValue(); break;
                case "PUBL": src.Publication = child.FullValue(); break;
                case "ABBR": src.Abbreviation = child.FullValue(); break;
                case "NOTE": src.NoteRaw     = child.FullValue(); break;
            }
        }
        return src;
    }

    public static GedMediaObject ParseMedia(GedRecord rec)
    {
        var media = new GedMediaObject { Xref = rec.Xref ?? "" };
        foreach (var child in rec.Children)
        {
            switch (child.Tag)
            {
                case "TITL":
                    media.Title = child.FullValue();
                    break;
                case "FILE":
                    var form = child.FirstChild("FORM");
                    media.Files.Add(new GedMediaFile(
                        child.FullValue(),
                        form?.Value ?? "",
                        form?.FirstChild("MEDI")?.Value,
                        child.FirstChild("TITL")?.FullValue()));
                    break;
            }
        }
        return media;
    }
}
