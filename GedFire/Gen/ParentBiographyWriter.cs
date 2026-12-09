using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// Writes the prose about a family's parents as one section across the page: the couple's notes, then the
/// husband's prose and the wife's, each part under a heading that names its subject.
/// </summary>
internal sealed class ParentBiographyWriter(NoteWriter notes)
{
    public void WriteSection(GedFamily fam, WebPage page)
    {
        var subjects = fam.Parents().Where(NoteWriter.HasBiography).ToList();
        if (fam.NarrativeNotes.Count == 0 && subjects.Count == 0) return;

        page.Write("<section class=\"bio\">\r\n");
        if (fam.NarrativeNotes.Count > 0)
        {
            WriteHeading(fam.CoupleName(), page);
            notes.WriteBiography(fam.NarrativeNotes, page);
        }
        foreach (var parent in subjects)
        {
            WriteHeading(fam.ParentName(parent), page);
            notes.WriteBiography(parent, page);
        }
        page.Write("</section>\r\n");
    }

    static void WriteHeading(string subject, WebPage page) =>
        page.Write("<h3>" + Escape(subject) + "</h3>\r\n");
}
