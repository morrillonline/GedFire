using System.Text.RegularExpressions;
using GedCore.Matching;

namespace GedCore.Validate.Evidence;

/// <summary>
/// New sources. GEN581: a new source whose title and author are those of a source the document or the changeset already
/// has, once case, punctuation, "&amp;", "U.S." and a leading "The" are set aside. GEN582: a title that contains the whole
/// of another's. GEN583 (policy sourceTitleScope "collection"): a title that names a person the citing items write, or a
/// single year, so the source is one record rather than its collection.
/// </summary>
internal sealed partial class NewSourceTitleRule : IEvidenceRule
{
    sealed record Titled(string Xref, string Title, string Normal, string Author);

    public void Check(EvidenceContext context, EvidenceReport report)
    {
        var created = context.NewSources.Where(op => !string.IsNullOrWhiteSpace(op.Title)).ToList();
        var held = context.Before.Records.Where(r => r.Tag == "SOUR" && r.Xref is not null && r.FirstChild("TITL")?.Value is { Length: > 0 })
            .Select(r => Title(r.Xref!, r.FirstChild("TITL")!.Value, r.FirstChild("AUTH")?.Value)).ToList();
        var fresh = created.Select(op => Title(op.Xref, op.Title!, op.Auth)).ToList();

        foreach (var source in fresh)
        {
            var others = held.Concat(fresh.Where(f => f.Xref != source.Xref)).ToList();
            if (others.FirstOrDefault(o => o.Normal == source.Normal && (o.Author == source.Author || o.Author.Length == 0 || source.Author.Length == 0)) is { } same)
                report.Warn("GEN581", $"new source {source.Xref} \"{source.Title}\" is {same.Xref} \"{same.Title}\"; cite the existing source " +
                    "(source.ref) instead of making another.", source.Xref, "SOUR");
            else if (others.FirstOrDefault(o => Contains(o.Normal, source.Normal) || Contains(source.Normal, o.Normal)) is { } near)
                report.Warn("GEN582", $"new source {source.Xref} \"{source.Title}\" nearly repeats {near.Xref} \"{near.Title}\"; cite one " +
                    "source for one collection.", source.Xref, "SOUR");

            if (context.Options.CollectionSourceTitles && RecordSpecific(context, source) is { } reason)
                report.Warn("GEN583", $"new source {source.Xref} \"{source.Title}\" {reason}; title the source for its collection and keep the " +
                    "record in the citation's page.", source.Xref, "SOUR");
        }
    }

    static Titled Title(string xref, string title, string? author) => new(xref, title, Normalize(title), Normalize(author ?? ""));

    /// <summary>Case folded, "&amp;" read as "and", "U.S." and "US" as "united states", punctuation and a leading "the" removed.</summary>
    public static string Normalize(string title)
    {
        string text = UnitedStates().Replace(CitedText.Fold(title).Replace("&", " and "), " united states ");
        var words = CitedText.Words(text).Select(w => w == "us" ? "united states" : w);
        string normal = string.Join(' ', words);
        return normal.StartsWith("the ", StringComparison.Ordinal) ? normal[4..] : normal;
    }

    // The shorter title's words, two or more, appear in order and together in the longer one.
    static bool Contains(string longer, string shorter) =>
        longer != shorter && shorter.Contains(' ') && $" {longer} ".Contains($" {shorter} ", StringComparison.Ordinal);

    static string? RecordSpecific(EvidenceContext context, Titled source)
    {
        if (SingleYear().IsMatch(source.Title)) return "names a single year";
        var title = CitedText.Words(source.Title).ToHashSet();
        foreach (string name in NamesWrittenBy(context, source.Xref))
        {
            var (given, surname) = GedNamePayload.Split(name);
            var surnames = CitedText.Words(surname).Where(w => w.Length > 1).ToList();
            var givens = CitedText.Words(given).Where(w => w.Length > 1).ToList();
            if (surnames.Any(title.Contains) && givens.Any(title.Contains))
                return $"names {NameAgreement.Display(name)}, a person the items citing it write";
        }
        return null;
    }

    // The names of the people the items that cite the source write facts, links or notes on.
    static IEnumerable<string> NamesWrittenBy(EvidenceContext context, string source)
    {
        var items = context.Items.Where(i => context.ItemCitationsOf(i).Any(c => c.Source == source)).Select(i => i.Number).ToHashSet();
        var people = context.Journal.Facts.Where(f => items.Contains(f.Item)).Select(f => f.Record)
            .Concat(context.Journal.Links.Where(l => items.Contains(l.Item)).Select(l => l.Person))
            .Concat(context.Notes.Where(n => items.Contains(n.Item)).Select(n => n.Record))
            .Distinct();
        return people.Select(context.Record).Where(r => r?.Tag == "INDI").Select(EvidenceValues.NameOf).Where(n => n.Length > 0);
    }

    [GeneratedRegex(@"\bu\.\s?s\.?(?=\s|$)")]
    private static partial Regex UnitedStates();

    // A four-digit year that is not one end of a range such as 1771-1907.
    [GeneratedRegex(@"(?<![\d\-–])\d{4}(?![\d\-–])")]
    private static partial Regex SingleYear();
}
