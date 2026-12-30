using System.Text.Json;

namespace GedCore.Proposals;

/// <summary>
/// One changeset's section as it is written: the claims it shows in full, the records they cite, and the author's commentary,
/// which is lettered once per distinct text.
/// </summary>
internal sealed class SectionContext(ParsedChangeset changeset, RecordIndex records, ProposalNames names, IReadOnlySet<ProposalClaim> shown, bool heldContext)
{
    readonly List<(string Text, SortedSet<string> Refs)> _commentary = [];
    readonly List<string> _cited = [];

    public ParsedChangeset Changeset => changeset;
    public ProposalNames Names => names;
    public RecordIndex Records => records;

    /// <summary>Whether the entry shows what the tree already holds; a fix pass shows only what changed.</summary>
    public bool HeldContext => heldContext;

    public IReadOnlyList<ProposalClaim> Shown => [.. changeset.Claims.Where(shown.Contains)];
    public bool IsShown(ProposalClaim claim) => shown.Contains(claim);

    public string Name(string? xref) => names.Of(xref, changeset);

    /// <summary>The source title or person's name an xref stands for, or null when neither is known.</summary>
    public string? NameOf(string xref) =>
        names.Source(xref, changeset) is var title && title != xref ? title
        : Name(xref) is var name && name != xref ? name
        : null;

    /// <summary>The records the section cites, in the order first cited.</summary>
    public IReadOnlyList<string> Cited => _cited;

    public IReadOnlyList<(string Text, SortedSet<string> Refs)> Commentary => _commentary;

    /// <summary>The records behind one citation, as R numbers joined by "+"; the source's title when it names no finding.</summary>
    public string RefsOf(ProposalClaim claim, ClaimCitation citation, ParsedChangeset? from = null)
    {
        from ??= changeset;
        var refs = RecordRefs(claim, citation, from);
        return refs.Count > 0 ? string.Join("+", refs) : names.Source(citation.Source, from);
    }

    List<string> RecordRefs(ProposalClaim claim, ClaimCitation citation, ParsedChangeset from) =>
        [.. from.FindingsOf(claim, citation).Select(id => Cite(id, from.Findings.TryGetValue(id, out var row) ? row : null))];

    /// <summary>The record's number, noting that this section cites it.</summary>
    public string Cite(string id, JsonElement? row)
    {
        string r = records.Ref(id, row);
        if (!_cited.Contains(r)) _cited.Add(r);
        return r;
    }

    /// <summary>A claim's marks as an entry prints them: its records in brackets, then a letter for each commentary.</summary>
    public string Marks(ProposalClaim claim)
    {
        var refs = new List<string>();
        var letters = new List<string>();
        foreach (var citation in claim.Citations.Where(c => !c.IsVoid || c.Commentary is not null))
        {
            var own = citation.IsVoid ? [] : RecordRefs(claim, citation, changeset);
            refs.AddRange(own.Where(r => !refs.Contains(r)));
            if (citation.Commentary is { } text) letters.Add(Letter(text, own));
        }
        return (refs.Count > 0 ? $" [{string.Join(", ", refs)}]" : "") + string.Concat(letters.Distinct().Select(l => $"^{l}^"));
    }

    string Letter(string text, IEnumerable<string> refs)
    {
        int at = _commentary.FindIndex(c => c.Text == text);
        if (at < 0)
        {
            _commentary.Add((text, new SortedSet<string>(StringComparer.Ordinal)));
            at = _commentary.Count - 1;
        }
        foreach (string r in refs) _commentary[at].Refs.Add(r);
        return LetterOf(at);
    }

    public static string LetterOf(int index) => $"{(char)('a' + index % 26)}{(index >= 26 ? (index / 26).ToString() : "")}";
}
