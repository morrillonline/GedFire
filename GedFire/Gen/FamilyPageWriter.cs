using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// Lays out one family's page: print buttons, breadcrumb, title, couple cards, the parents' biographies, children and
/// gallery, and after the page's sources the family's Register sketch, which only Print Document shows.
/// </summary>
internal sealed class FamilyPageWriter(
    ParentCardWriter parents, ParentBiographyWriter biographies, ChildCardWriter children, SourceWriter sources,
    MediaRenderer media, RegisterWriter register)
{
    public void Write(GedIndividual anchor, WebPage page, GedFamily fam)
    {
        page.Write(PrintControls.Html);
        page.Write("<nav class=\"crumb\"><a href=\"index.html\">Index of Names</a>" +
                   " &nbsp;›&nbsp; " + Escape(anchor.LastName) +
                   " &nbsp;›&nbsp; " + Escape(anchor.Husbandname()) + "</nav>\r\n");

        // The family's own citations support its links.
        page.Write("<h1 class=\"fam-title\">" + Escape(fam.Description()));
        sources.WriteAll(fam.Sources, page);
        page.Write("</h1>\r\n");

        page.Write("<div class=\"couple\">\r\n");
        if (fam.Husband != null)
            parents.Write(fam.Husband, "Husband", page, fam);
        if (fam.Wife != null)
            parents.Write(fam.Wife, "Wife", page, fam);
        page.Write("</div>\r\n");

        biographies.WriteSection(fam, page);
        children.WriteSection(fam, page);

        // Family/spouse photos not already shown as a parent's portrait.
        media.WriteGallery(fam, page);

        // The sketch numbers its notes apart from the page's, under ids of its own.
        var document = new WebPage { Url = page.Url, NoteIdPrefix = "d", NotesHeading = "Notes" };
        register.Write(anchor, fam, document);
        page.WriteAfterNotes(PrintControls.Document(document.FinalizeBody()));
    }
}
