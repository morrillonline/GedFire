using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>Writes the marriage lines of a card: a short line linking to the couple's page, or the marriage told in full.</summary>
internal sealed class MarriageWriter(
    FactWriter facts, SourceWriter sources, NoteWriter notes, PersonLinks links, FamilyUrlResolver urls)
{
    // How a spouse's facts are told after their name in a marriage line.
    enum SpouseDetail { None, Vitals, All }

    // "Also m." list for parent cards: other marriages, excluding the current spouse.
    public void WriteAlsoMarried(GedIndividual person, GedFamily currentFam, WebPage page)
    {
        var currentSpouse = currentFam.SpouseOf(person);
        var others = person.FamSpouse.Where(f => f.SpouseOf(person) != currentSpouse).ToList();
        if (others.Count == 0) return;

        page.Write("<dt>Also m.</dt><dd>\r\n");
        int ord = 2;
        foreach (var f in others)
        {
            var spouse = f.SpouseOf(person);
            if (spouse == null) { ord++; continue; }
            // A marriage with children has a page of its own; a childless one is told in full here,
            // with the spouse's own facts when they appear nowhere else.
            if (f.Children.Count > 0)
                WriteShort(person, spouse, f, ord, showOrd: true, page);
            else
                WriteFull(person, spouse, f, ord, showOrd: true, page,
                    ToldOnlyInline(spouse) ? SpouseDetail.All : SpouseDetail.None);
            ord++;
        }
        page.Write("</dd>\r\n");
    }

    // Married row for a child card. A child with a family page gets a "family page →" link per child-producing
    // marriage; a child without one shows full spouse detail inline, since the card is their only record.
    public void WriteChildMarriages(GedIndividual child, WebPage page, bool hasOwnPage)
    {
        if (child.FamSpouse.Count == 0) return;

        page.Write("<dt>Married</dt><dd>\r\n");

        bool multipleMarriages = child.FamSpouse.Count > 1;
        int ord = 1;

        foreach (var f in child.FamSpouse)
        {
            var spouse = f.SpouseOf(child);
            if (spouse == null) continue;

            bool spouseIsChildless = ToldOnlyInline(spouse);

            // Full inline detail when the child has no page of their own, or the spouse has no parents and no
            // children and so appears nowhere else on the site.
            bool useFull = !hasOwnPage || spouseIsChildless;
            if (!useFull)
                WriteShort(child, spouse, f, ord, multipleMarriages, page);
            else
                WriteFull(child, spouse, f, ord, multipleMarriages, page,
                    spouseIsChildless ? SpouseDetail.All : SpouseDetail.Vitals);

            ord++;
        }

        page.Write("</dd>\r\n");
    }

    // A spouse is told only in their partner's marriage line when they have no parents and no children on the site.
    static bool ToldOnlyInline(GedIndividual spouse) => spouse.IsChildless() && spouse.FamChild == null;

    void WriteShort(GedIndividual person, GedIndividual spouse, GedFamily f, int ord, bool showOrd, WebPage page)
    {
        page.Write("<p class=\"marr\">");
        if (showOrd) page.Write("<span class=\"ord\">(" + ord + ")</span> ");

        bool hasFamilyPage = f.Children.Count > 0;
        string familyUrl = hasFamilyPage ? urls.FamilyUrl(f) : "";
        bool isCurrentPage = familyUrl == page.Url;

        page.Write(links.SpouseNameHtml(person, spouse, page.Url));

        if (hasFamilyPage && !isCurrentPage)
            page.Write(" <a class=\"tofam\" href=\"" + EscapeAttribute(familyUrl) + "\">family page →</a>");

        page.Write("</p>\r\n");
    }

    void WriteFull(GedIndividual person, GedIndividual spouse, GedFamily f, int ord, bool showOrd, WebPage page,
        SpouseDetail detail)
    {
        page.Write("<p class=\"marr\">");
        if (showOrd) page.Write("<span class=\"ord\">(" + ord + ")</span> ");

        page.Write(links.SpouseNameHtml(person, spouse, page.Url));
        bool toldOnlyHere = detail != SpouseDetail.None && ToldOnlyInline(spouse);
        if (toldOnlyHere) sources.WriteNameCitations(spouse, page);

        // A childless couple has no page whose title carries the family's own citations.
        if (f.Children.Count == 0) sources.WriteAll(f.Sources, page);
        facts.WriteMarriagePhrases(f, page);

        if (detail != SpouseDetail.None)
            WriteSpouseDetails(person, spouse, detail, page);
        page.Write("</p>\r\n");

        // The couple's notes, the notes of a spouse told only here, and of that spouse's other childless marriages.
        notes.WriteNarrativeNotes(f.NarrativeNotes, page);
        if (toldOnlyHere)
        {
            notes.WritePersonNotes(spouse, page);
            foreach (var other in spouse.FamSpouse.Where(o => o != f && o.Children.Count == 0))
                notes.WriteNarrativeNotes(other.NarrativeNotes, page);
        }
    }

    // The spouse's facts in a muted line: "Silas b. 1830; occupation Peddler; d. 1890; m. (2) …". The line is
    // opened by its first clause, so a spouse with nothing to tell gets none.
    void WriteSpouseDetails(GedIndividual partner, GedIndividual spouse, SpouseDetail detail, WebPage page)
    {
        string first = Escape(spouse.FirstName.Length > 0 ? spouse.FirstName : spouse.Fullname);

        // Each clause after the first is set off by a semicolon; the first names the spouse.
        bool wrote = false;
        void Clause()
        {
            page.Write(wrote ? "; " : "<br><span class=\"sub\">" + first + " ");
            wrote = true;
        }
        void FactClause(GedEvent? fact, string? word = null)
        {
            if (fact == null) return;
            Clause();
            facts.WritePhrase(fact, page, word);
        }

        FactClause(spouse.Birth, "b.");
        if (detail == SpouseDetail.All)
            foreach (var fact in FactSequence.Chronological(FactSequence.Life(spouse))) FactClause(fact);
        FactClause(spouse.DeathOrBurial, "d.");
        if (spouse.Death != null) FactClause(spouse.Burial, "bur.");
        if (detail == SpouseDetail.All)
            foreach (var fact in FactSequence.Chronological(FactSequence.AfterDeath(spouse))) FactClause(fact);
        if (spouse.Will != null)
        {
            FactClause(spouse.Will, "leaving a will dated");
            if (spouse.Probate != null)
            {
                page.Write(", ");
                facts.WritePhrase(spouse.Probate, page, "proved");
            }
        }
        else FactClause(spouse.Probate, "leaving an estate probated");

        WriteOtherMarriages(partner, spouse, page, Clause);
        if (wrote) page.Write(".</span>");
    }

    // The spouse's marriages other than the one to the partner whose line this is.
    void WriteOtherMarriages(GedIndividual partner, GedIndividual spouse, WebPage page, Action clause)
    {
        for (int x = 0; x < spouse.FamSpouse.Count; x++)
        {
            var other = spouse.FamSpouse[x];
            var otherSpouse = other.SpouseOf(spouse);
            if (otherSpouse == null || otherSpouse == partner) continue;
            clause();
            page.Write("m. (" + (x + 1) + ") " + Escape(otherSpouse.IsMale ? otherSpouse.Husbandname() : otherSpouse.Wifename(spouse)));
            if (otherSpouse.FamChild != null)
                page.Write((otherSpouse.IsMale ? ", the son of " : ", the daughter of ") + Escape(otherSpouse.FamChild.FamilyPhrase()));
            if (other.Children.Count == 0) sources.WriteAll(other.Sources, page);
            facts.WriteMarriagePhrases(other, page);
        }
    }
}
