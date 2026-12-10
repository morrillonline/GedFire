using GedCore;
using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>Writes a child's card in a family page's Children section.</summary>
internal sealed class ChildCardWriter(
    FactWriter facts, NoteWriter notes, MarriageWriter marriages, SourceWriter sources, FamilyUrlResolver urls)
{
    public void WriteSection(GedFamily fam, WebPage page)
    {
        if (fam.Children.Count == 0) return;
        page.Write("<section class=\"fam-children\">\r\n");
        page.Write("<h3 class=\"sec\">Children</h3>\r\n");
        page.Write("<div class=\"children\">\r\n");
        for (int i = 0; i < fam.Children.Count; i++)
            WriteCard(fam.Children[i], i + 1, page);
        page.Write("</div>\r\n");
        page.Write("</section>\r\n");
    }

    void WriteCard(GedIndividual child, int birthOrder, WebPage page)
    {
        string url = urls.IndividualUrl(child);
        bool hasOwnPage = url.Length > 0 && url != page.Url;

        page.Write("<div class=\"child\">\r\n");
        page.Write("<div class=\"hd\">");
        page.Write("<span class=\"ord\">" + RegisterNumber(birthOrder, hasOwnPage) + "</span> ");
        page.Write("<span class=\"nm\">");
        if (hasOwnPage)
            page.Write("<a href=\"" + EscapeAttribute(url) + "\">" + Escape(NameOf(child)) + "</a>");
        else
        {
            // A child with a page of their own has their name's citations there.
            page.Write(Escape(NameOf(child)));
            sources.WriteNameCitations(child, page);
        }
        page.Write("</span>");
        string years = YearSpan(child);
        if (years.Length > 0)
            page.Write("<span class=\"yr\">" + years + "</span>");
        page.Write("</div>\r\n");

        page.Write("<dl class=\"facts\">\r\n");

        // A child with a page of their own is summarized here; a childless
        // child's card is their only record, so it carries every fact.
        if (hasOwnPage)
        {
            facts.WriteRow(child.Birth, page, compact: true);
            facts.WriteDeathRows(child, page, compact: true);
        }
        else
            facts.WritePersonFacts(child, page, compact: true);

        marriages.WriteChildMarriages(child, page, hasOwnPage);
        WriteNeverMarried(child, page);

        page.Write("</dl>\r\n");

        if (!hasOwnPage)
            notes.WritePersonNotes(child, page);

        page.Write("</div>\r\n");
    }

    // The Register numbers children in lowercase roman numerals, and marks with "+" a child whose line is carried forward.
    static string RegisterNumber(int birthOrder, bool carriedForward) =>
        (carriedForward ? "+ " : "") + Roman(birthOrder) + ".";

    static string Roman(int number)
    {
        (int Value, string Numeral)[] numerals =
            [(1000, "m"), (900, "cm"), (500, "d"), (400, "cd"), (100, "c"), (90, "xc"), (50, "l"), (40, "xl"), (10, "x"), (9, "ix"), (5, "v"), (4, "iv"), (1, "i")];
        var roman = new System.Text.StringBuilder();
        foreach (var (value, numeral) in numerals)
            for (; number >= value; number -= value) roman.Append(numeral);
        return roman.ToString();
    }

    // A daughter is named by her birth surname, without any married-name chain.
    static string NameOf(GedIndividual child) =>
        child.IsMale
            ? child.Husbandname()
            : (child.Title.Length > 0
                ? child.Title + " " + child.FirstMiddle() + " " + child.LastName
                : child.FirstMiddle() + " " + child.LastName);

    static string YearSpan(GedIndividual child)
    {
        int birthYear = GedDate.ParseYear(child.Birth?.Date);
        int deathYear = GedDate.ParseYear(child.DeathOrBurial?.Date);
        string years = "";
        if (birthYear > 0) years = birthYear.ToString();
        if (deathYear > 0) years += "–" + deathYear.ToString();
        return years;
    }

    // A recorded never-married answer fills the Married row of a child no marriage is recorded for.
    void WriteNeverMarried(GedIndividual child, WebPage page)
    {
        if (child.FamSpouse.Count > 0 || child.NeverMarried is not { } answer) return;
        page.Write("<dt>Married</dt><dd>Never married");
        sources.WriteAll(answer.Sources, page);
        page.Write("</dd>\r\n");
    }
}
