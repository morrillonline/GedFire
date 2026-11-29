using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>Writes a parent's card on a family page: name, portrait, facts, parents, other marriages and notes.</summary>
internal sealed class ParentCardWriter(
    FactWriter facts, NoteWriter notes, MarriageWriter marriages, MediaRenderer media, PersonLinks links)
{
    public void Write(GedIndividual person, string role, WebPage page, GedFamily fam)
    {
        bool isHusband = person == fam.Husband;
        // The couple's own facts and notes are told once, on the first card.
        bool tellsTheCouple = person == (fam.Husband ?? fam.Wife);
        string displayName = isHusband
            ? person.Husbandname()
            : person.Wifename(fam.SpouseOf(person));

        page.Write("<div class=\"person\">\r\n");
        page.Write("<div class=\"role\">" + role + "</div>\r\n");
        page.Write("<h2>" + Escape(displayName) + "</h2>\r\n");
        media.WritePortrait(person, page);
        page.Write("<dl class=\"facts\">\r\n");

        facts.WritePersonFacts(person, page, compact: false);

        if (tellsTheCouple)
            foreach (var fact in FactSequence.Family(fam))
                facts.WriteRow(fact, page, compact: false);

        WriteParents(person, page);
        marriages.WriteAlsoMarried(person, fam, page);

        page.Write("</dl>\r\n");
        if (tellsTheCouple) notes.WriteNarrativeNotes(fam.NarrativeNotes, page);
        notes.WritePersonNotes(person, page);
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
