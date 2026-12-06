using GedCore.Apply;
using GedCore.Matching;

namespace GedCore.Validate.Evidence;

/// <summary>
/// GEN533: a name with a word no cited text states. Each surname word, and each given name of two or more letters (or a
/// form of it, Wm for William), must be a word of the cited text; an initial must be a one-letter word there, or begin a
/// word other than the surname. A new person's text is everything the item cites for them. Cleared by commentary.
/// </summary>
internal sealed class UnstatedNameRule : IEvidenceRule
{
    public void Check(EvidenceContext context, EvidenceReport report)
    {
        foreach (var write in context.Journal.Facts.Where(f => f.Tag == "NAME" && f.WrittenValue is not null))
            CheckName(context, report, write.Item, write.Record, write.WrittenValue!, write.Citations);

        foreach (var person in context.NewPeople)
            CheckName(context, report, person.Item, person.Xref, person.Name, CitationsNaming(context, person));
    }

    static void CheckName(EvidenceContext context, EvidenceReport report, int item, string record, string name, IReadOnlyList<Citation> citations)
    {
        var text = context.TextOf(citations);
        if (text.IsEmpty) return;

        var missing = MissingWords(name, text).ToList();
        if (missing.Count > 0)
            report.WarnUnlessExplained("GEN533", EvidenceContext.HasCommentary(citations),
                $"{EvidenceValues.ItemLabel(item)}: {record} name \"{name}\": {string.Join(", ", missing.Select(w => $"\"{w}\""))} " +
                "is stated in no cited text.", record, "NAME");
    }

    static IEnumerable<string> MissingWords(string name, CitedText text)
    {
        var (given, surname) = GedNamePayload.Split(name);
        var givens = given.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (surname is null && givens.Count > 0)
        {
            surname = givens[^1];
            givens.RemoveAt(givens.Count - 1);
        }

        var surnames = CitedText.Words(surname).ToHashSet();
        foreach (string word in surnames.Where(w => !IsPlaceholder(w) && !text.HasWord(w)))
            yield return word;

        foreach (string token in givens)
        {
            string core = token.Trim('.', ',');
            if (core.Length == 0 || IsPlaceholder(core)) continue;
            if (core.Length == 1 && char.IsLetter(core[0]))
            {
                string initial = CitedText.Fold(core);
                if (!text.HasWord(initial) && !text.AllWords.Any(w => w.StartsWith(initial, StringComparison.Ordinal) && !surnames.Contains(w)))
                    yield return token;
            }
            else if (core.Length >= 2 && !text.HasWord(core) && !text.AllWords.Any(w => NameAgreement.SameGivenName(w, core)))
                yield return token;
        }
    }

    static bool IsPlaceholder(string word) => UnknownName.IsPlaceholder(PersonNameNormalizer.Normalize(word));

    // Everything the item cites for a new person: the writes on them, and the ops that name them.
    static IReadOnlyList<Citation> CitationsNaming(EvidenceContext context, CreatedPerson person) =>
    [
        .. context.Journal.Facts.Where(f => f.Item == person.Item
            && (f.NewPerson == person.Placeholder || f.Record == person.Xref || EvidenceOps.Names(f.Op, person.Placeholder)))
            .SelectMany(f => f.Citations),
        .. context.Journal.Links.Where(l => l.Item == person.Item && (l.Person == person.Xref || EvidenceOps.Names(l.Op, person.Placeholder)))
            .GroupBy(l => l.Op).SelectMany(g => g.First().Citations),
        .. context.Notes.Where(n => n.Item == person.Item && n.Record == person.Xref).SelectMany(n => n.Op.Citations),
    ];
}
