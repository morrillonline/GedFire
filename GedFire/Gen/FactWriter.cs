using GedCore;
using static GedFire.Gen.EventProse;
using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// Writes facts. Every fact a card shows is one dt/dd row in the same form: value and date, its footnotes,
/// then place and detail clauses in a muted span. A parent card reads "at Place"; a compact child card "· Place".
/// </summary>
internal sealed class FactWriter(SourceWriter sources)
{
    // Born; the life's facts in date order; Died and Buried; what followed; the will.
    public void WritePersonFacts(GedIndividual person, WebPage page, bool compact)
    {
        WriteRow(person.Birth, page, compact);
        foreach (var fact in FactSequence.Chronological(FactSequence.Life(person)))
            WriteRow(fact, page, compact);
        WriteDeathRows(person, page, compact);
        foreach (var fact in FactSequence.Chronological(FactSequence.AfterDeath(person)))
            WriteRow(fact, page, compact);
        WriteWillRow(person, page, compact);
    }

    // A burial stands in for a missing death; beside a death it is shown as "Buried".
    public void WriteDeathRows(GedIndividual person, WebPage page, bool compact)
    {
        WriteRow(person.DeathOrBurial, page, compact, heading: "Died");
        if (person.Death != null)
            WriteRow(person.Burial, page, compact);
    }

    public void WriteRow(GedEvent? fact, WebPage page, bool compact, string? heading = null)
    {
        if (fact == null) return;
        page.Write("<dt>" + Escape(heading ?? FactText.Heading(fact)) + "</dt><dd>");
        WriteBody(fact, page, compact);
        page.Write("</dd>\r\n");
    }

    // A fact in running prose: "occupation Miller in Salem, Mass., 1850 (details)", footnoted.
    // A word such as "b." or "m." names a vital in place of its label. A list abbreviates; running text spells out.
    // Punctuation that closes the phrase goes before its note, as Chicago places a note.
    public void WritePhrase(GedEvent fact, WebPage page, string? word = null, ProseForm form = ProseForm.List, string closing = "")
    {
        string phrase = Sentence(fact, word, form);
        var details = FactText.Details(fact);
        if (details.Count > 0) phrase += " (" + string.Join("; ", details) + ")";
        page.Write(Escape(phrase) + Closing(phrase, closing));
        sources.WriteAll(fact.Sources, page);
    }

    // A typed fact's value is a statement of its own, so it follows "Type:" and a comma sets off its place and date.
    static string Sentence(GedEvent fact, string? word, ProseForm form)
    {
        bool stated = word is null && fact.Value.Length > 0 && FactText.TypeName(fact) is not null;
        string named = (word ?? FactText.Word(fact)) + (stated ? ":" : "");
        string told = fact.Value.Length > 0 ? named + " " + fact.Value : named;
        return EventString(fact, form) is { Length: > 0 } when ? told + (stated ? ", " : " ") + when : told;
    }

    // A marriage told in prose after the spouse's name: " — m. in Place, date; divorce …", the couple's facts in date order.
    public void WriteMarriagePhrases(GedFamily fam, WebPage page)
    {
        string separator = " — ";
        foreach (var fact in FactSequence.Family(fam))
        {
            page.Write(separator);
            WritePhrase(fact, page, fact == fam.Marriage ? "m." : null);
            separator = "; ";
        }
    }

    // A will and its probate share one row: the will, then where and when it was proved.
    void WriteWillRow(GedIndividual person, WebPage page, bool compact)
    {
        if (person.Will is not { } will)
        {
            WriteRow(person.Probate, page, compact);
            return;
        }
        page.Write("<dt>" + Escape(FactText.Heading(will)) + "</dt><dd>");
        WriteBody(will, page, compact);
        if (person.Probate is { } probate)
        {
            page.Write(", proved " + Escape(EventString(probate)));
            sources.WriteAll(probate.Sources, page);
            WriteDetails(FactText.Details(probate), page, compact);
        }
        page.Write("</dd>\r\n");
    }

    void WriteBody(GedEvent fact, WebPage page, bool compact)
    {
        page.Write(Escape(string.Join(", ", new[] { fact.Value, ProseDate(fact.Date) }.Where(s => s.Length > 0))));
        var secondary = new List<string>();
        if (fact.Place.Length > 0)
            secondary.Add((compact ? "· " : "at ") + PlaceAbbr(fact.Place));
        secondary.AddRange(FactText.Details(fact));
        WriteDetails(secondary, page, compact);
        // The note closes the statement it supports, as Chicago places it.
        sources.WriteAll(fact.Sources, page);
    }

    static void WriteDetails(IReadOnlyCollection<string> clauses, WebPage page, bool compact)
    {
        if (clauses.Count == 0) return;
        page.Write(" <span class=\"" + (compact ? "sub" : "place") + "\">" + Escape(string.Join("; ", clauses)) + "</span>");
    }
}
