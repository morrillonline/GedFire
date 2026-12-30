using System.Text;
using GedCore;
using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>Writes the paged Index of Names and the index of those pages.</summary>
internal sealed class IndexPageWriter(
    GedModel model, FamilyUrlResolver urls, IReadOnlySet<string> writtenFamilyUrls, SitePageWriter pages)
{
    const int PageSize = 200;

    public void Write(string dir)
    {
        var inds = model.SortedIndividuals;
        var files = new List<string>();
        var titles = new Dictionary<string, string>();
        int totalPages = (int)Math.Ceiling((double)inds.Count / PageSize);
        int pageNum = 0;

        for (int start = 0; start < inds.Count; start += PageSize)
        {
            int end = Math.Min(start + PageSize - 1, inds.Count - 1);
            string fileName = "index" + pageNum + ".html";
            string title = PageTitle(inds, start, end);

            var page = new WebPage();
            page.Write(PageBody(inds, start, end, pageNum, totalPages));
            pages.Write(Path.Combine(dir, fileName), page, "Index: " + title);

            files.Add(fileName);
            titles[fileName] = title;
            pageNum++;
        }

        WriteIndexOfIndexes(dir, files, titles);
    }

    // A link target is safe only if a page with that URL was written.
    bool TargetExists(string url) => url.Length > 0 && writtenFamilyUrls.Contains(url);

    static string PageTitle(List<GedIndividual> sorted, int from, int to)
    {
        var first = sorted[from];
        var last = sorted[to];
        string r = first.LastName + ",";
        if (first.FirstMiddle().Length > 0) r += first.FirstMiddle()[0];
        r += " - " + last.LastName + ",";
        if (last.FirstMiddle().Length > 0) r += last.FirstMiddle()[0];
        return r;
    }

    string PageBody(List<GedIndividual> sorted, int from, int to, int pageNum, int totalPages)
    {
        var sb = new StringBuilder();

        sb.Append("<h1 class=\"idx-title\">Index of Names</h1>\r\n");
        sb.Append("<p class=\"count\"><b>" + (to - from + 1) + "</b> names on this page &nbsp;·&nbsp; ");
        sb.Append("<b>" + model.Individuals.Count + "</b> individuals total</p>\r\n");

        AppendPager(sb, pageNum, totalPages);

        sb.Append("<div class=\"tbl\">\r\n");
        sb.Append("<table class=\"index\">\r\n");
        sb.Append("<thead><tr>");
        sb.Append("<th>Name</th><th>Born</th><th>Died</th><th>Spouse(s)</th><th>Place(s)</th>");
        sb.Append("</tr></thead>\r\n");
        sb.Append("<tbody>\r\n");

        for (int i = from; i <= to; i++)
            sb.Append(Row(sorted[i]));

        sb.Append("</tbody></table></div>\r\n");

        AppendPager(sb, pageNum, totalPages);

        return sb.ToString();
    }

    static void AppendPager(StringBuilder sb, int pageNum, int totalPages)
    {
        if (totalPages <= 1) return;
        sb.Append("<div class=\"pager\">");
        if (pageNum > 0)
            sb.Append("<a href=\"index" + (pageNum - 1) + ".html\">← Previous</a>");
        else
            sb.Append("<span></span>");
        sb.Append("<span class=\"where\">Page " + (pageNum + 1) + " of " + totalPages + "</span>");
        if (pageNum < totalPages - 1)
            sb.Append("<a href=\"index" + (pageNum + 1) + ".html\">Next →</a>");
        else
            sb.Append("<span></span>");
        sb.Append("</div>\r\n");
    }

    string Row(GedIndividual ind)
    {
        string url = urls.IndividualUrl(ind);
        if (url.Length == 0) return "";

        string birth = ind.Birth?.Date != null ? GedDate.ParseYear(ind.Birth.Date).ToString() : "";
        string death = GedDate.ParseYear(ind.DeathOrBurial?.Date).ToString();
        if (birth == "0") birth = "";
        if (death == "0") death = "";

        // A person with several child-producing marriages has no single page to link to:
        // each spouse links to that marriage's page instead.
        var childFamilies = ind.FamiliesByMarriage().Where(f => f.Children.Count > 0).ToList();
        bool severalPages = childFamilies.Count > 1;
        string spouseCell = severalPages ? LinkedSpouseCell(ind) : Escape(SpouseShortString(ind));

        var sb = new StringBuilder();
        sb.Append("<tr>");
        sb.Append("<td data-label=\"Name\">" + NameCell(ind, url, severalPages) + "</td>");
        sb.Append("<td class=\"num\" data-label=\"Born\">" + Escape(birth) + "</td>");
        sb.Append("<td class=\"num\" data-label=\"Died\">" + Escape(death) + "</td>");
        sb.Append("<td data-label=\"Spouse(s)\" class=\"sub\">" + spouseCell + "</td>");
        sb.Append("<td data-label=\"Place(s)\" class=\"sub\">" + Escape(ShortPlaces(ind)) + "</td>");
        sb.Append("</tr>\r\n");
        return sb.ToString();
    }

    // The resolver mints a URL for every person, but a childless couple's page is never written:
    // show that person unlinked rather than link a 404.
    string NameCell(GedIndividual ind, string url, bool severalPages)
    {
        string name = Escape(ind.FirstMiddle() + " " + ind.LastName);
        return !severalPages && TargetExists(url)
            ? "<a class=\"nm\" href=\"" + EscapeAttribute(url) + "\">" + name + "</a>"
            : "<span class=\"nm\">" + name + "</span>";
    }

    string LinkedSpouseCell(GedIndividual indi)
    {
        var parts = new List<string>();
        foreach (var f in indi.FamiliesByMarriage())
        {
            var spouse = f.SpouseOf(indi);
            if (spouse == null || spouse.FirstName.Length == 0) continue;
            string familyUrl = f.Children.Count > 0 ? urls.FamilyUrl(f) : "";
            parts.Add(TargetExists(familyUrl)
                ? "<a href=\"" + EscapeAttribute(familyUrl) + "\">" + Escape(spouse.FirstName) + "</a>"
                : Escape(spouse.FirstName));
        }
        return string.Join(", ", parts);
    }

    static string SpouseShortString(GedIndividual indi)
    {
        var parts = new List<string>();
        foreach (var f in indi.FamiliesByMarriage())
        {
            var spouse = f.SpouseOf(indi);
            if (spouse?.FirstName.Length > 0)
                parts.Add(spouse.FirstName);
        }
        if (parts.Count > 0) return string.Join(", ", parts);
        int years = YearsOld(indi);
        return years is >= 0 and <= 16 ? "d.y." : "";
    }

    static int YearsOld(GedIndividual indi)
    {
        var born = GedDate.Parse(indi.Birth?.Date);
        var died = GedDate.Parse(indi.DeathOrBurial?.Date);
        if (born == null || died == null) return -1;
        return (int)((died.Value - born.Value).TotalDays / 365.0);
    }

    static string ShortPlaces(GedIndividual indi)
    {
        var seen = new List<string>();
        void Add(string place)
        {
            if (place.Length == 0) return;
            int comma = place.LastIndexOf(',');
            string last = comma >= 0 ? place[(comma + 1)..].Trim() : place;
            if (!seen.Contains(last)) seen.Add(last);
        }
        Add(indi.Birth?.Place ?? "");
        foreach (var f in indi.FamiliesByMarriage()) Add(f.Marriage?.Place ?? "");
        Add(indi.DeathOrBurial?.Place ?? "");
        return string.Join(", ", seen);
    }

    void WriteIndexOfIndexes(string dir, List<string> files, Dictionary<string, string> titles)
    {
        var sb = new StringBuilder();
        sb.Append("<h1 class=\"idx-title\">Index of Names</h1>\r\n");
        sb.Append("<p class=\"count\"><b>" + model.Individuals.Count +
                  "</b> individuals &nbsp;·&nbsp; <b>" + model.Families.Count +
                  "</b> families</p>\r\n");
        sb.Append("<ul class=\"idx-list\">\r\n");
        foreach (var f in files)
            sb.Append("  <li><a href=\"" + f + "\">" + Escape(titles[f]) + "</a></li>\r\n");
        sb.Append("</ul>\r\n");

        var page = new WebPage();
        page.Write(sb.ToString());
        pages.Write(Path.Combine(dir, "index.html"), page, "Index of Names");
    }
}
