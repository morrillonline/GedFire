using System.Net;
using System.Text.RegularExpressions;
using GedCore.Proposals;

namespace GedFire.Gen;

/// <summary>
/// The facts a family's page prints, as plain text: the sentences of its Register sketch and the rows of its cards,
/// written by the writers the site uses, without footnote marks or notes.
/// </summary>
public static partial class FamilyPageText
{
    /// <summary>The lines each family page of <paramref name="after"/> prints that <paramref name="before"/>'s did not.</summary>
    public static IReadOnlyList<PrintedBlock> Changes(GedModel before, GedModel after) => ChangesFrom(before)(after);

    /// <summary><see cref="Changes"/> against one <paramref name="before"/>, whose pages are written only once.</summary>
    public static Func<GedModel, IReadOnlyList<PrintedBlock>> ChangesFrom(GedModel before)
    {
        var held = Pages(before).ToDictionary(block => block.Key, block => block.Lines);
        return after => [.. Pages(after)
            .Select(block => new PrintedBlock(block.Heading, Added(held.GetValueOrDefault(block.Key, []), block.Lines)))
            .Where(block => block.Lines.Count > 0)];
    }

    static List<string> Added(IReadOnlyList<string> held, IReadOnlyList<string> lines)
    {
        var unmatched = held.ToList();
        return [.. lines.Where(line => !unmatched.Remove(line))];
    }

    static IEnumerable<(string Key, string Heading, IReadOnlyList<string> Lines)> Pages(GedModel model)
    {
        var urls = new FamilyUrlResolver();
        var sources = new SourceWriter();
        var notes = new NoteWriter(sources);
        var facts = new FactWriter(sources);
        var links = new PersonLinks(urls);
        var marriages = new MarriageWriter(facts, sources, notes, links, urls);
        var register = new RegisterWriter(facts, sources, notes, urls);
        var parents = new ParentCardWriter(facts, sources, marriages, new MediaRenderer(MediaOptions.None), links);
        var children = new ChildCardWriter(facts, notes, marriages, sources, urls);

        foreach (var fam in model.GedcomFamilies.Where(f => f.HasPage()))
        {
            string url = urls.FamilyUrl(fam);
            string page = $"{fam.Description()} ({fam.Xref})";

            var sentences = register.SentenceHtml(RegisterDocument.Anchor(fam)!, fam, url).Select(Plain).Where(s => s.Length > 1);
            yield return (fam.Xref + " sketch", "Register sketch, " + page, [.. sentences]);

            var cards = new[] { fam.Husband, fam.Wife }.OfType<GedIndividual>()
                .SelectMany(person => Rows(person, url, card => parents.Write(person, "", card, fam)))
                .Concat(fam.Children.SelectMany((child, i) => Rows(child, url, card => children.WriteCard(child, i + 1, card))));
            yield return (fam.Xref + " cards", "Cards, " + page, [.. cards]);
        }
    }

    // "Ann Hale — Probate: 1890" for each row of a card; a row of marriages gives a line to each.
    static IEnumerable<string> Rows(GedIndividual person, string url, Action<WebPage> write)
    {
        var card = new WebPage { Url = url };
        write(card);
        foreach (System.Text.RegularExpressions.Match row in Row().Matches(card.Body))
        {
            string body = row.Groups["body"].Value;
            var marriages = Marriage().Matches(body).Select(m => m.Groups["line"].Value).ToList();
            foreach (string value in marriages.Count > 0 ? marriages : [body])
                yield return $"{GedCore.GedNamePayload.Plain(person.Fullname)} — {Plain(row.Groups["label"].Value)}: {Plain(value)}";
        }
    }

    static string Plain(string html) =>
        Spaces().Replace(WebUtility.HtmlDecode(Tag().Replace(Unprinted().Replace(html, "").Replace("<br>", " "), "").Replace('\u00a0', ' ')), " ").Trim();

    // What a line leaves out: footnote marks and generation numbers, notes, page links, and a child's ordinal,
    // which shifts when an elder sibling is added.
    [GeneratedRegex("<sup[^>]*>.*?</sup>|<p class=\"bio-inline\">.*?</p>|<a class=\"tofam\"[^>]*>.*?</a>|<span class=\"rg-ord\">.*?</span>", RegexOptions.Singleline)]
    private static partial Regex Unprinted();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex("<dt>(?<label>.*?)</dt><dd>(?<body>.*?)</dd>", RegexOptions.Singleline)]
    private static partial Regex Row();

    [GeneratedRegex("<p class=\"marr\">(?<line>.*?)</p>", RegexOptions.Singleline)]
    private static partial Regex Marriage();
}
