using GedCore.Correlation;

namespace GedFire.Correlation;

/// <summary>One new person a finding declares, as R7 compares them.</summary>
/// <param name="Context">Declared by a context finding, which draft_correlation drafts no entry for.</param>
public sealed record NewPersonDeclaration(string Finding, string Xref, string Name, string? Sex, bool Context);

/// <summary>
/// Declarations likely to be one person. Unless <see cref="Ambiguous"/> (one finding declares two of them), each member is
/// proposed onto <see cref="Placeholder"/> under <see cref="Name"/>.
/// </summary>
public sealed record NewPersonGroup(string? Placeholder, string? Name, bool Ambiguous, IReadOnlyList<NewPersonDeclaration> Members);

/// <summary>
/// Finds one new person declared under two placeholders or two spellings across findings: the sex does not differ, the
/// surnames are equal or one edit apart (both at least four letters), and the first given names are equal or one is the
/// other's initial. Each group is proposed onto the fullest name: the most letters in whole-word parts, then the most parts.
/// </summary>
public static class NewPersonGroups
{
    public static IReadOnlyList<NewPersonGroup> Find(IReadOnlyList<NewPersonDeclaration> declarations)
    {
        var groups = new List<NewPersonGroup>();
        foreach (var members in Cluster(declarations))
        {
            if (members.Select(m => m.Xref).Distinct().Count() < 2 && members.Select(m => Spelling(m.Name)).Distinct().Count() < 2) continue;
            if (members.GroupBy(m => m.Finding).Any(g => g.Select(m => m.Xref).Distinct().Count() > 1))
            {
                groups.Add(new NewPersonGroup(null, null, true, members));
                continue;
            }
            var canonical = members.OrderByDescending(m => Fullness(m.Name).Letters).ThenByDescending(m => Fullness(m.Name).Parts).First();
            groups.Add(new NewPersonGroup(canonical.Xref, canonical.Name, false, members));
        }
        return groups;
    }

    /// <summary>Proposes each drafted member's rename and name onto its group's, with a to-do naming the whole group.</summary>
    public static void Propose(NewPersonGroup group, IReadOnlyDictionary<string, CorrelationDraftEntry> entries)
    {
        if (group.Ambiguous) return;
        string list = string.Join("; ", group.Members.Select(m => $"\"{m.Name}\" {m.Xref} in {m.Finding}"));
        foreach (var member in group.Members)
        {
            if (!entries.TryGetValue(member.Finding, out var entry)) continue;
            bool rename = member.Xref != group.Placeholder;
            bool rewrite = Spelling(member.Name) != Spelling(group.Name!);
            if (rename) entry.Rename.Add(new XrefPair(member.Xref, group.Placeholder!));
            if (rewrite && !entry.People.Any(p => p.Xref == group.Placeholder)) entry.People.Add(new PersonPatch(group.Placeholder!, group.Name, null));
            string proposed = rename || rewrite
                ? $"proposed {(rename ? $"rename {member.Xref} to {group.Placeholder} and " : "")}the name \"{group.Name}\""
                : "this declaration is the one the others are proposed onto";
            entry.Todo(TodoCodes.SamePerson, $"one new person across findings? {list}. {Capital(proposed)}: confirm they are one person and the name, or remove the proposal and keep them apart.");
        }
    }

    static List<List<NewPersonDeclaration>> Cluster(IReadOnlyList<NewPersonDeclaration> declarations)
    {
        int[] parent = [.. Enumerable.Range(0, declarations.Count)];
        int Root(int i) => parent[i] == i ? i : parent[i] = Root(parent[i]);
        for (int i = 0; i < declarations.Count; i++)
            for (int j = i + 1; j < declarations.Count; j++)
                if (LikelyOnePerson(declarations[i], declarations[j])) parent[Root(j)] = Root(i);
        return [.. Enumerable.Range(0, declarations.Count).GroupBy(Root).Select(g => g.Select(i => declarations[i]).ToList())];
    }

    public static bool LikelyOnePerson(NewPersonDeclaration p, NewPersonDeclaration q)
    {
        if (p.Sex is not null && q.Sex is not null && p.Sex != q.Sex) return false;
        string s = NameParts.Surname(p.Name), t = NameParts.Surname(q.Name);
        string g = NameParts.FirstGiven(p.Name), h = NameParts.FirstGiven(q.Name);
        if (s.Length == 0 || t.Length == 0 || g.Length == 0 || h.Length == 0 || !OneEditApart(s, t)) return false;
        return g == h || g.Length == 1 && h.StartsWith(g, StringComparison.Ordinal) || h.Length == 1 && g.StartsWith(h, StringComparison.Ordinal);
    }

    static bool OneEditApart(string a, string b)
    {
        if (a == b) return true;
        if (Math.Abs(a.Length - b.Length) > 1 || Math.Min(a.Length, b.Length) < 4) return false;
        int i = 0;
        while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        return a[(i + (a.Length >= b.Length ? 1 : 0))..] == b[(i + (b.Length >= a.Length ? 1 : 0))..];
    }

    static (int Letters, int Parts) Fullness(string name)
    {
        var words = NameParts.Words(name);
        return (words.Where(w => w.Length > 1).Sum(w => w.Length), words.Count);
    }

    static string Spelling(string name) => string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
