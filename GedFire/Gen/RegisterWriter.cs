using GedCore;
using static GedFire.Gen.EventProse;
using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// Writes a family as a sketch in the style of the NEHGS Register, for print. The subject is named in small capitals
/// with their generation and ancestry line, their vital records and marriages are told in sentences, their biography
/// follows, and the children are listed i, ii, iii with their facts abbreviated. The phrases are those of
/// <see cref="FactWriter"/> and <see cref="EventProse"/>, so the sketch and the cards say the same things.
/// </summary>
internal sealed class RegisterWriter(FactWriter facts, SourceWriter sources, NoteWriter notes, FamilyUrlResolver urls)
{
    static readonly string[] Ordinals = ["first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth"];

    // One part of a sentence: the words that lead into it, and how it writes itself given the punctuation that closes
    // it. The punctuation opening the next part closes this one, so it stands before this part's note.
    sealed record Part(string Lead, Action<string> Write);

    /// <summary>
    /// The family's Register sketch with its notes, in the block a family page hides until Print Document, as the page at
    /// <paramref name="pageUrl"/> prints it. The sketch numbers its notes apart from the page's, under ids of its own.
    /// </summary>
    public string Sketch(GedIndividual subject, GedFamily fam, string pageUrl)
    {
        var document = new WebPage { Url = pageUrl, NoteIdPrefix = "d", NotesHeading = "Notes" };
        Write(subject, fam, document);
        return PrintControls.Document(document.FinalizeBody());
    }

    void Write(GedIndividual subject, GedFamily fam, WebPage document)
    {
        int? generation = RegisterLineage.Generation(subject);
        document.Write("<h2 class=\"rg-title\">" + Escape(fam.Description()) + "</h2>\r\n");
        document.Write("<p class=\"rg-sketch\">");
        foreach (var sentence in Sentences(subject, generation))
            sentence(document);
        document.Write("</p>\r\n");

        notes.WriteBiography(fam.NarrativeNotes, document);
        foreach (var parent in fam.Parents())
            notes.WriteBiography(parent, document);

        WriteChildren(subject, fam, generation, document);
    }

    /// <summary>
    /// The HTML of each sentence of the sketch's first paragraph, then of each child's entry, without the notes their
    /// footnote marks point to.
    /// </summary>
    public IEnumerable<string> SentenceHtml(GedIndividual subject, GedFamily fam, string pageUrl)
    {
        int? generation = RegisterLineage.Generation(subject);
        var children = fam.Children.Select((child, i) =>
            (Action<WebPage>)(page => WriteChild(child, i, (generation ?? 0) + 1, page)));
        foreach (var sentence in Sentences(subject, generation).Concat(children))
        {
            var page = new WebPage { Url = pageUrl };
            sentence(page);
            yield return page.Body;
        }
    }

    IEnumerable<Action<WebPage>> Sentences(GedIndividual subject, int? generation)
    {
        yield return page =>
        {
            WriteHeading(subject, generation, page);
            WriteVitals(subject, page);
        };
        yield return page => WriteBurial(subject, page);
        yield return page => WriteBaptism(subject, page);

        var marriages = subject.Marriages();
        for (int i = 0; i < marriages.Count; i++)
        {
            var (fam, index) = (marriages[i], i);
            yield return page => WriteMarriage(subject, fam, index, marriages.Count, page);
        }
    }

    void WriteHeading(GedIndividual subject, int? generation, WebPage document)
    {
        document.Write("<span class=\"rg-name\">" + RegisterLineage.NameHtml(subject, generation) + "</span>");
        WriteNameCitations(subject, document);
        if (RegisterLineage.LineHtml(subject) is { Length: > 0 } line)
            document.Write(" " + line);
    }

    // "was born in Place, date and died there date."
    void WriteVitals(GedIndividual subject, WebPage document)
    {
        var parts = new List<Part>();
        AddEvent(parts, " ", subject.Birth, "was born", "", document);
        AddEvent(parts, parts.Count > 0 ? " and " : " ", subject.Death ?? subject.Burial,
            subject.Death != null ? "died" : "was buried", subject.Birth?.Place ?? "", document);
        if (parts.Count == 0)
        {
            document.Write(Closing(subject.Fullname, "."));
            return;
        }
        WriteParts(parts, ".", document);
    }

    // A burial beside a death is a sentence of its own.
    void WriteBurial(GedIndividual subject, WebPage document)
    {
        if (subject.Death == null || subject.Burial is not { } burial) return;
        var buried = new List<Part>();
        AddEvent(buried, " ", burial, Pronoun(subject) + " was buried", subject.Death.Place, document);
        WriteParts(buried, ".", document);
    }

    // "He married, first, in Place, date, MERCY WHITFIELD, who was born … and died …, daughter of John and Ann (Hale) Whitfield."
    void WriteMarriage(GedIndividual subject, GedFamily fam, int index, int count, WebPage document)
    {
        var spouse = fam.SpouseOf(subject)!;
        string married = Pronoun(subject) + " married" + (count > 1 ? ", " + Ordinal(index) + "," : "");

        var parts = new List<Part>();
        bool told = AddEvent(parts, " ", fam.Marriage, married, "", document);
        if (!told) parts.Add(Plain(" ", Escape(married), document));
        parts.Add(new Part(told ? ", " : " ",
            closing =>
            {
                string name = SpouseName(subject, spouse);
                document.Write("<span class=\"rg-name\">" + Escape(name) + "</span>" + Closing(name, closing));
                sources.WriteAll(fam.Sources, document);
            }));
        AddSpouseVitals(parts, spouse, document);
        if (spouse.FamChild is { } parents)
            parts.Add(Plain(", ", (spouse.IsMale ? "son of " : "daughter of ") + Escape(parents.FamilyPhrase().Trim()), document));
        WriteParts(parts, ".", document);
    }

    // "who was born …, was baptized … and died …"
    void AddSpouseVitals(List<Part> parts, GedIndividual spouse, WebPage document)
    {
        string birthPlace = spouse.Birth?.Place ?? "";
        bool born = AddEvent(parts, ", ", spouse.Birth, "who was born", "", document);
        bool baptized = Baptisms(spouse).FirstOrDefault() is { } baptism &&
            AddEvent(parts, ", ", baptism, (born ? "was " : "who was ") + BaptismWord(baptism), birthPlace, document);
        bool told = born || baptized;
        AddEvent(parts, told ? " and " : ", ", spouse.DeathOrBurial,
            (told ? "" : "who ") + (spouse.Death != null ? "died" : "was buried"), birthPlace, document);
    }

    void WriteBaptism(GedIndividual subject, WebPage document)
    {
        var parts = Baptisms(subject)
            .Select((fact, i) => Phrase(i == 0 ? " " : "; ", fact,
                i == 0 ? Pronoun(subject) + " was " + BaptismWord(fact) : null, ProseForm.Text, document))
            .ToList();
        if (parts.Count > 0) WriteParts(parts, ".", document);
    }

    static IEnumerable<GedEvent> Baptisms(GedIndividual person) =>
        FactSequence.Chronological(person.OtherEvents.Where(f => f.Tag is "BAPM" or "CHR"));

    static string BaptismWord(GedEvent baptism) => baptism.Tag == "CHR" ? "christened" : "baptized";

    // A child's entry leaves out property and titles; a title shows only with the name.
    static IEnumerable<GedEvent> ChildFacts(GedIndividual child) =>
        FactSequence.Chronological(FactSequence.Life(child)).Where(f => f.Tag is not ("PROP" or "TITL"));

    // The name's citations, with those of a title that only the name tells.
    void WriteNameCitations(GedIndividual person, WebPage document)
    {
        sources.WriteNameCitations(person, document);
        foreach (var title in person.Attributes.Where(f => FactSequence.IsToldByName(person, f)))
            sources.WriteAll(title.Sources, document);
    }

    // "Children of Nathaniel¹ and Mercy (Whitfield) Ash:", then each child: "i. HARRIET² ASH, b. …; d. …; m. …, JOSIAH BROOK.",
    // with "+" before the number of a child whose own page continues the line.
    void WriteChildren(GedIndividual subject, GedFamily fam, int? generation, WebPage document)
    {
        if (fam.Children.Count == 0) return;
        document.Write("<p class=\"rg-lead\">Children of " + ParentsHtml(subject, fam, generation) + ":</p>\r\n");
        document.Write("<ol class=\"rg-children\">\r\n");
        for (int i = 0; i < fam.Children.Count; i++)
            WriteChild(fam.Children[i], i, (generation ?? 0) + 1, document);
        document.Write("</ol>\r\n");
    }

    void WriteChild(GedIndividual child, int index, int generation, WebPage document)
    {
        string url = urls.IndividualUrl(child);
        bool hasOwnPage = url.Length > 0 && url != document.Url;

        document.Write("<li><span class=\"rg-ord\">" + ChildNumber.Of(index + 1, carriedForward: hasOwnPage) + "</span> ");
        var parts = new List<Part>
        {
            // The generation is given on the first child only.
            new("", closing =>
            {
                document.Write("<span class=\"rg-name\">" + RegisterLineage.NameHtml(child, index == 0 ? generation : null) + "</span>" + Closing(child.Fullname, closing));
                if (!hasOwnPage) WriteNameCitations(child, document);
            }),
        };
        string Lead() => parts.Count == 1 ? ", " : "; ";
        void Add(GedEvent? fact, string? word = null)
        {
            if (fact != null) parts.Add(Phrase(Lead(), fact, word, ProseForm.List, document));
        }

        Add(child.Birth, "b.");
        // A child with a page of their own is summarized here, as on the cards.
        if (!hasOwnPage)
            foreach (var fact in ChildFacts(child)) Add(fact);
        Add(child.DeathOrBurial, child.Death != null ? "d." : "bur.");
        if (child.Death != null) Add(child.Burial, "bur.");

        var marriages = child.Marriages();
        for (int i = 0; i < marriages.Count; i++)
            parts.Add(ChildMarriage(Lead(), child, marriages[i], marriages.Count > 1 ? "m. (" + (i + 1) + ")" : "m.", document));

        WriteParts(parts, ".", document);
        if (!hasOwnPage) notes.WritePersonNotes(child, document);
        document.Write("</li>\r\n");
    }

    // "m. in Place, date, JOSIAH BROOK"; the marriage's note stands after its comma.
    Part ChildMarriage(string lead, GedIndividual child, GedFamily fam, string word, WebPage document) => new(lead, closing =>
    {
        string name = SpouseName(child, fam.SpouseOf(child)!);
        string spouse = "<span class=\"rg-name\">" + Escape(name) + "</span>";
        if (fam.Marriage is { } marriage)
        {
            facts.WritePhrase(marriage, document, word, ProseForm.List, ",");
            document.Write(" " + spouse + Closing(name, closing));
        }
        else document.Write(Escape(word) + " " + spouse + Closing(name, closing));
    });

    static void WriteParts(IReadOnlyList<Part> parts, string end, WebPage document)
    {
        for (int i = 0; i < parts.Count; i++)
        {
            string lead = parts[i].Lead;
            if (i > 0 && OpeningPunctuation(lead).Length > 0) lead = lead[1..];
            document.Write(lead);
            parts[i].Write(i == parts.Count - 1 ? end : OpeningPunctuation(parts[i + 1].Lead));
        }
    }

    static string OpeningPunctuation(string lead) => lead.Length > 0 && lead[0] is ',' or ';' ? lead[..1] : "";

    Part Plain(string lead, string html, WebPage document) => new(lead, closing => document.Write(html + Closing(html, closing)));

    Part Phrase(string lead, GedEvent fact, string? word, ProseForm form, WebPage document) =>
        new(lead, closing => facts.WritePhrase(fact, document, word, form, closing));

    // A part for an event with a date or a place; a place the sentence has already named reads "there".
    bool AddEvent(List<Part> parts, string lead, GedEvent? fact, string verb, string namedPlace, WebPage document)
    {
        if (fact == null || (fact.Date.Length == 0 && fact.Place.Length == 0)) return false;
        string when = fact.Place.Length > 0 && fact.Place == namedPlace
            ? "there" + (fact.Date.Length > 0 ? " " + ProseDate(fact.Date, ProseForm.Text) : "")
            : EventString(fact, ProseForm.Text);
        parts.Add(new Part(lead, closing =>
        {
            document.Write(Escape(verb + " " + when) + Closing(when, closing));
            sources.WriteAll(fact.Sources, document);
        }));
        return true;
    }

    // "Nathaniel¹ and Mercy (Whitfield) Ash", the subject carrying their generation when they have one.
    static string ParentsHtml(GedIndividual subject, GedFamily fam, int? generation)
    {
        if (fam.Husband is not { } husband) return RegisterLineage.NameHtml(fam.Wife!, generation);
        if (fam.Wife is not { } wife) return RegisterLineage.NameHtml(husband, generation);
        string Given(GedIndividual person) =>
            Escape(person.FirstMiddle()) + (person == subject && generation is { } number ? RegisterLineage.Superscript(number.ToString()) : "");
        return Given(husband) + " and " + Given(wife) + MaidenName(wife) + " " + Escape(husband.LastName);
    }

    // Blank, not omitted, when unknown: without it the husband's surname reads as her birth name.
    static string MaidenName(GedIndividual wife)
    {
        bool unknown = wife.SurnameUnknown || wife.LastName.Length == 0;
        if (!unknown) return " (" + Escape(wife.LastName) + ")";
        return RegisterLineage.IsUnnamed(wife) ? "" : " (" + GedIndividual.UnknownString + ")";
    }

    // A wife is named as she was when she married: "Martha (Dandridge) Custis".
    static string SpouseName(GedIndividual person, GedIndividual spouse) =>
        spouse.IsMale ? spouse.Husbandname() : spouse.Wifename(person);

    static string Pronoun(GedIndividual person) =>
        person.Sex switch { "M" => "He", "F" => "She", _ => person.FirstName.Length > 0 ? person.FirstName : person.Fullname };

    static string Ordinal(int index) => index < Ordinals.Length ? Ordinals[index] : "(" + (index + 1) + ")";
}
