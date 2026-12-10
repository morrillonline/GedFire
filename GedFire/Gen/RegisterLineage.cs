using static GedFire.Gen.Html;

namespace GedFire.Gen;

/// <summary>
/// A person's place in their line, as the Register heads a sketch: "Nathaniel³ Ash (Jonathan², John¹)". The line runs
/// up through the father, or the mother where no father is recorded, to the earliest ancestor the file knows, who is
/// generation 1; no number is shared across the tree.
/// </summary>
internal static class RegisterLineage
{
    const int MaxGenerations = 60;

    /// <summary>The person's parent, then grandparent and so on, nearest first.</summary>
    public static IReadOnlyList<GedIndividual> Ancestors(GedIndividual person)
    {
        var line = new List<GedIndividual>();
        var seen = new HashSet<GedIndividual> { person };
        for (var parent = ParentOf(person); parent != null && line.Count < MaxGenerations && seen.Add(parent); parent = ParentOf(parent))
            line.Add(parent);
        return line;
    }

    public static int Generation(GedIndividual person) => Ancestors(person).Count + 1;

    /// <summary>
    /// The ancestry line in parentheses, or "" for the earliest ancestor known. Given names stand alone; a surname is
    /// added where the line changes surname, through a mother. Successive ancestors of one name share it: "John³⁻²".
    /// </summary>
    public static string LineHtml(GedIndividual person)
    {
        var ancestors = Ancestors(person);
        if (ancestors.Count == 0) return "";

        var parts = new List<string>();
        string childSurname = person.LastName;
        for (int i = 0; i < ancestors.Count;)
        {
            int last = i;
            while (last + 1 < ancestors.Count && SameName(ancestors[last + 1], ancestors[i])) last++;
            int from = ancestors.Count - i, to = ancestors.Count - last;
            parts.Add(Escape(LineName(ancestors[i], childSurname)) + Superscript(from == to ? $"{from}" : $"{from}–{to}"));
            childSurname = ancestors[last].LastName;
            i = last + 1;
        }
        return "(" + string.Join(", ", parts) + ")";
    }

    /// <summary>The person's name with their generation after the given names: "Nathaniel³ Ash".</summary>
    public static string NameHtml(GedIndividual person, int? generation)
    {
        string given = person.Title.Length > 0 ? person.Title + " " + person.FirstMiddle() : person.FirstMiddle();
        string sup = generation is { } g ? Superscript(g.ToString()) : "";
        return Escape(given) + sup + (person.LastName.Length > 0 ? " " + Escape(person.LastName) : "");
    }

    public static string Superscript(string text) => "<sup class=\"gen\">" + text + "</sup>";

    static GedIndividual? ParentOf(GedIndividual person) => person.FamChild?.Husband ?? person.FamChild?.Wife;

    static string LineName(GedIndividual ancestor, string childSurname) =>
        ancestor.LastName == childSurname || ancestor.LastName.Length == 0
            ? ancestor.FirstMiddle()
            : ancestor.FirstMiddle() + " " + ancestor.LastName;

    static bool SameName(GedIndividual a, GedIndividual b) => a.FirstMiddle() == b.FirstMiddle() && a.LastName == b.LastName;
}
