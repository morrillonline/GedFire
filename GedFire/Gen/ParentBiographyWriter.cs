using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// Writes the parents' narrative notes as one section across a family page, the husband's before the wife's,
/// each under a heading that names its subject.
/// </summary>
internal sealed class ParentBiographyWriter(NoteWriter notes)
{
    public void WriteSection(GedFamily fam, WebPage page)
    {
        var subjects = new[] { fam.Husband, fam.Wife }
            .OfType<GedIndividual>()
            .Where(parent => parent.NarrativeNotes.Count > 0)
            .ToList();
        if (subjects.Count == 0) return;

        page.Write("<section class=\"bio\">\r\n");
        foreach (var parent in subjects)
        {
            page.Write("<h3>" + Escape(fam.ParentName(parent)) + "</h3>\r\n");
            notes.WriteBiography(parent.NarrativeNotes, page);
        }
        page.Write("</section>\r\n");
    }
}
