using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// Writes the prose and media about a family's parents as one section across the page: the couple's notes, then the
/// husband's prose and media and the wife's, each part under a heading that names its subject, and last the family's
/// media. Each media object prints once, sized to the section; a portrait stays on its card.
/// </summary>
internal sealed class ParentBiographyWriter(NoteWriter notes, MediaRenderer media)
{
    sealed record Part(GedIndividual Parent, string Figures);

    public void WriteSection(GedFamily fam, WebPage page)
    {
        var shown = fam.Parents().Select(p => p.Portrait?.Target).OfType<GedMediaObject>().ToHashSet();
        var parts = fam.Parents()
            .Select(p => new Part(p, media.BiographyFigures(Unshown(p.BiographyMedia, shown))))
            .Where(p => NoteWriter.HasBiography(p.Parent) || p.Figures.Length > 0)
            .ToList();
        string familyFigures = media.BiographyFigures(Unshown(fam.Media, shown));
        if (fam.NarrativeNotes.Count == 0 && parts.Count == 0 && familyFigures.Length == 0) return;

        if (familyFigures.Length > 0 || parts.Any(p => p.Figures.Length > 0)) page.Write(MediaRenderer.BiographyStyle);
        page.Write("<section class=\"bio\">\r\n");
        if (fam.NarrativeNotes.Count > 0)
        {
            WriteHeading(fam.CoupleName(), page);
            notes.WriteBiography(fam.NarrativeNotes, page);
        }
        foreach (var part in parts)
        {
            WriteHeading(fam.ParentName(part.Parent), page);
            notes.WriteBiography(part.Parent, page);
            page.Write(part.Figures);
        }
        if (familyFigures.Length > 0)
        {
            if (parts.Count > 0 || fam.NarrativeNotes.Count == 0) WriteHeading(fam.CoupleName(), page);
            page.Write(familyFigures);
        }
        page.Write("</section>\r\n");
    }

    // A couple photo is typically linked from both partners and the family, so each object prints only where first met.
    static List<GedMediaLink> Unshown(IEnumerable<GedMediaLink> links, HashSet<GedMediaObject> shown) =>
        [.. links.Where(l => shown.Add(l.Target))];

    static void WriteHeading(string subject, WebPage page) =>
        page.Write("<h3>" + Escape(subject) + "</h3>\r\n");
}
