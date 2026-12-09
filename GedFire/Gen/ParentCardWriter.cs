using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// Writes a parent's card on a family page: name and its citations, portrait, facts, parents and other marriages.
/// Prose about the parent and the couple is told below the cards, by <see cref="ParentBiographyWriter"/>.
/// </summary>
internal sealed class ParentCardWriter(
    FactWriter facts, SourceWriter sources, MarriageWriter marriages, MediaRenderer media, PersonLinks links)
{
    public void Write(GedIndividual person, string role, WebPage page, GedFamily fam)
    {
        // The couple's own facts are told once, on the first card.
        bool tellsTheCouple = person == (fam.Husband ?? fam.Wife);

        page.Write("<div class=\"person\">\r\n");
        page.Write("<div class=\"role\">" + role + "</div>\r\n");
        page.Write("<h2>" + Escape(fam.ParentName(person)));
        sources.WriteNameCitations(person, page);
        page.Write("</h2>\r\n");
        media.WritePortrait(person, page);
        page.Write("<dl class=\"facts\">\r\n");

        facts.WritePersonFacts(person, page, compact: false);

        if (tellsTheCouple)
            foreach (var fact in FactSequence.Family(fam))
                facts.WriteRow(fact, page, compact: false);

        WriteParents(person, page);
        marriages.WriteAlsoMarried(person, fam, page);

        page.Write("</dl>\r\n");
        page.Write("</div>\r\n");
    }

    void WriteParents(GedIndividual person, WebPage page)
    {
        if (person.FamChild == null) return;
        string father = person.FamChild.Husband != null
            ? links.FullnameHtml(person.FamChild.Husband, page.Url, null) : "";
        string mother = person.FamChild.Wife != null
            ? links.FullnameHtml(person.FamChild.Wife, page.Url, person.FamChild.Husband) : "";
        if (father.Length > 0) page.Write("<dt>Father</dt><dd>" + father + "</dd>\r\n");
        if (mother.Length > 0) page.Write("<dt>Mother</dt><dd>" + mother + "</dd>\r\n");
    }
}
