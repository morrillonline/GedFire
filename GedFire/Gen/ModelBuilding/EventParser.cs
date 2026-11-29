using GedCore;

namespace GedFire.Gen.ModelBuilding;

/// <summary>Builds a <see cref="GedEvent"/> from a fact record: an event, an attribute or a family fact.</summary>
internal sealed class EventParser(SourceRefParser sourceRefs, MediaLinkParser mediaLinks)
{
    // Fact substructures a reader is shown; the rest (SDATE, UID, RESN, …) are bookkeeping.
    static readonly HashSet<string> DetailTags =
    [
        "TYPE", "AGE", "CAUS", "AGNC", "RELI", "ADDR", "NOTE",
    ];

    // Sources can live under the event directly or under its DATE or PLAC child.
    public GedEvent Parse(GedRecord rec, string tag)
    {
        string value = rec.FullValue().Trim();
        var ev = new GedEvent { Tag = tag, Value = value == "Y" ? "" : value };
        foreach (var child in rec.Children)
        {
            switch (child.Tag)
            {
                case "DATE":
                    ev.Date = child.FullValue();
                    foreach (var s in sourceRefs.SourceRefsOf(child)) ev.Sources.Add(s);
                    break;
                case "PLAC":
                    ev.Place = child.FullValue();
                    foreach (var s in sourceRefs.SourceRefsOf(child)) ev.Sources.Add(s);
                    break;
                case "SOUR":
                    ev.Sources.Add(sourceRefs.Parse(child));
                    break;
                case "OBJE":
                    mediaLinks.AddEventLink(child, ev);
                    break;
                case "HUSB" or "WIFE" when child.FirstChild("AGE")?.Value is { Length: > 0 } age:
                    ev.Details.Add(new GedEventDetail(child.Tag, age));
                    break;
                case var detail when DetailTags.Contains(detail) && !child.IsPointerValue
                                     && child.FullValue().Trim() is { Length: > 0 } text:
                    ev.Details.Add(new GedEventDetail(detail, text));
                    break;
            }
        }
        return ev;
    }
}
