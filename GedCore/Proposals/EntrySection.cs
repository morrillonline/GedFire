using System.Text;
using System.Text.RegularExpressions;

namespace GedCore.Proposals;

/// <summary>
/// R1, the entry: each person a changeset writes on, as a compiled genealogy prints them. What the tree holds is plain;
/// what the changeset writes is bold, marked with the records that support it and a letter for each commentary.
/// </summary>
internal static partial class EntrySection
{
    public static void Write(SectionContext context, StringBuilder markdown)
    {
        var claims = context.Shown;
        if (People(context, claims).Count == 0) markdown.AppendLine("No person's entry changes; see Claims.").AppendLine();
        foreach (string person in People(context, claims))
            markdown.AppendLine(Person(context, person, claims)).AppendLine();
        if (context.Commentary.Count == 0) return;

        markdown.AppendLine("Commentary:").AppendLine();
        for (int i = 0; i < context.Commentary.Count; i++)
        {
            var (text, refs) = context.Commentary[i];
            markdown.AppendLine($"- {SectionContext.LetterOf(i)}. *{EntryText.OneLine(text)}*{(refs.Count > 0 ? $" [{string.Join(", ", refs)}]" : "")}");
        }
        markdown.AppendLine();
    }

    // Everyone a fact, note or link is written on, in the order first named; a family's facts are its partners'.
    static List<string> People(SectionContext context, IReadOnlyList<ProposalClaim> claims)
    {
        var people = new List<string>();
        void Add(string? xref)
        {
            if (xref is not null && !people.Contains(xref) && context.Names.IsPerson(xref, context.Changeset)) people.Add(xref);
        }
        foreach (var claim in claims)
        {
            foreach (string field in new[] { "person", "spouse", "child", "parent" }) Add(Json.Text(claim.Op, field));
            if (claim.Record is not { } record) continue;
            if (!context.Names.IsFamily(record, context.Changeset)) Add(record);
            else
            {
                var (husband, wife) = context.Names.Couple(record, context.Changeset);
                Add(husband);
                Add(wife);
            }
        }
        return people;
    }

    static string Person(SectionContext context, string xref, IReadOnlyList<ProposalClaim> claims)
    {
        var held = context.HeldContext ? context.Names.Held(xref) : null;
        var written = claims.Where(c => c.Kind == "createOrUpdateVital" && c.Record == xref).ToList();
        var parts = new List<string>();

        var writtenOnce = written.Where(c => EntryText.IsSingleValued(c.Tag)).ToList();
        foreach (var fact in held?.Facts.Where(f => EntryText.IsSingleValued(f.Tag) && writtenOnce.All(w => w.Tag != f.Tag)) ?? [])
            parts.Add($"{EntryText.Label(fact.Tag)} {EntryText.Fact(fact.Date, fact.Place, fact.Value)}");
        parts.AddRange(writtenOnce.Select(c => Bold(context, c, $"{EntryText.Label(c.Tag)} {Written(c)}")));

        var timeline = (held?.Facts.Where(f => !EntryText.IsSingleValued(f.Tag)) ?? [])
            .Select(f => (Year: Year(f.Date), Text: $"{EntryText.Label(f.Tag)} {EntryText.Fact(f.Date, f.Place, f.Value)}"))
            .Concat(written.Where(c => !EntryText.IsSingleValued(c.Tag)).Select(c => (Year: Year(Json.Text(c.Op, "date")), Text: Bold(context, c, $"{EntryText.Label(c.Tag)} {Written(c)}"))));
        parts.AddRange(timeline.OrderBy(t => t.Year).Select(t => t.Text));

        parts.AddRange(Marriages(context, xref, held, claims));
        parts.AddRange(Links(context, xref, claims));
        parts.AddRange(claims.Where(c => c.Kind == "deleteVital" && c.Record == xref)
            .Select(c => $"**{EntryText.Label(c.Tag)} withdrawn{Selector(c)}**{context.Marks(c)}"));
        parts.AddRange(claims.Where(c => c.Kind.StartsWith("deleteCitation", StringComparison.Ordinal) && c.Record == xref)
            .Select(c => $"**citation of {context.Names.Source(Json.Text(c.Op, "source"), context.Changeset)} " +
                $"{(c.Kind == "deleteCitation" ? "removed from" : "trimmed on")} {c.Tag ?? "the record or a note"}**"));
        parts.AddRange(claims.Where(c => c.Kind == "createOrUpdateCitation" && c.Record == xref)
            .Select(c => $"citation added to {(c.Tag is null ? "a note" : EntryText.Label(c.Tag))}{Selector(c)}{context.Marks(c)}"));

        bool isNew = context.Names.Held(xref) is null && context.Changeset.People.ContainsKey(xref);
        var lines = new StringBuilder($"**{context.Name(xref).ToUpperInvariant()}** ({xref}){(isNew ? " — new to the tree" : "")}");
        lines.Append(parts.Count > 0 ? $", {string.Join("; ", parts)}." : ".");
        AppendNotes(context, xref, held, claims, lines);
        return lines.ToString();
    }

    // A note the changeset writes is read beside the person's held notes, which it must not repeat.
    static void AppendNotes(SectionContext context, string xref, HeldPerson? held, IReadOnlyList<ProposalClaim> claims, StringBuilder lines)
    {
        var notes = claims.Where(c => c.Kind is "createOrUpdateNote" or "deleteNote" && c.Record == xref).ToList();
        if (notes.Count == 0) return;
        foreach (string note in held?.Notes ?? []) lines.AppendLine().AppendLine().Append($"> {EntryText.OneLine(note)}");
        foreach (var note in notes)
        {
            lines.AppendLine().AppendLine();
            lines.Append(note.Kind == "deleteNote"
                ? $"> ~~{EntryText.OneLine(Json.Text(note.Op, "note"))}~~ (withdrawn){context.Marks(note)}"
                : $"> **{EntryText.OneLine(Json.Text(note.Op, "text"))}**{context.Marks(note)}");
        }
    }

    static IEnumerable<string> Marriages(SectionContext context, string xref, HeldPerson? held, IReadOnlyList<ProposalClaim> claims)
    {
        var marriages = new Dictionary<string, (string Spouse, string Held, List<string> Written)>(StringComparer.Ordinal);
        foreach (var marriage in held?.Marriages ?? [])
            marriages[marriage.Family] = (marriage.Spouse ?? "", marriage.Marriage is { } m ? EntryText.Fact(m.Date, m.Place, null) : "", []);
        foreach (var link in claims.Where(c => c.Kind == "createOrUpdateSpouse" && (Json.Text(c.Op, "person") == xref || Json.Text(c.Op, "spouse") == xref)))
        {
            string family = Json.Text(link.Op, "family") ?? link.Key;
            string other = Json.Text(link.Op, "person") == xref ? Json.Text(link.Op, "spouse")! : Json.Text(link.Op, "person")!;
            var written = marriages.TryGetValue(family, out var known) ? known.Written : [];
            if (Json.Object(link.Op, "marriage") is { } m) written.Add($"**{EntryText.Fact(Json.Text(m, "date"), Json.Text(m, "place"), null)}**");
            marriages[family] = ($"**{context.Name(other)}**{context.Marks(link)}", known.Held ?? "", written);
        }
        foreach (var fact in claims.Where(c => c.Kind == "createOrUpdateVital" && c.Tag == "MARR" && c.Record is not null))
        {
            var (husband, wife) = context.Names.Couple(fact.Record!, context.Changeset);
            if (husband != xref && wife != xref) continue;
            if (!marriages.TryGetValue(fact.Record!, out var known))
                marriages[fact.Record!] = known = (context.Name(husband == xref ? wife : husband), "", []);
            known.Written.Add(Bold(context, fact, Written(fact)));
        }
        foreach (var (spouse, heldMarriage, written) in marriages.Values)
        {
            string when = written.Count > 0 ? string.Join("; ", written) : heldMarriage;
            yield return $"m.{(when.Length > 0 ? $" {when}," : "")} {spouse}";
        }
    }

    static IEnumerable<string> Links(SectionContext context, string xref, IReadOnlyList<ProposalClaim> claims)
    {
        foreach (var link in claims)
        {
            if (link.Kind == "createOrUpdateChild")
            {
                var (husband, wife) = context.Names.Couple(Json.Text(link.Op, "family") ?? "", context.Changeset);
                if (Json.Text(link.Op, "child") == xref) yield return $"**child of {context.Name(Json.Text(link.Op, "family"))}**{context.Marks(link)}";
                else if (husband == xref || wife == xref) yield return $"child added: **{context.Name(Json.Text(link.Op, "child"))}**{context.Marks(link)}";
            }
            else if (link.Kind == "createOrUpdateParent" && Json.Text(link.Op, "person") == xref)
                yield return $"**{Json.Text(link.Op, "role")}: {context.Name(Json.Text(link.Op, "parent"))}**{context.Marks(link)}";
            else if (link.Kind is "deleteChild" && Json.Text(link.Op, "child") == xref)
                yield return $"**no longer a child of {context.Name(Json.Text(link.Op, "family"))}**";
            else if (link.Kind is "deleteParent" && Json.Text(link.Op, "person") == xref)
                yield return $"**{Json.Text(link.Op, "role")} removed**";
        }
    }

    static string Bold(SectionContext context, ProposalClaim claim, string text) => $"**{text}**{context.Marks(claim)}";

    static string Written(ProposalClaim claim) =>
        EntryText.Fact(Json.Text(claim.Op, "date"), Json.Text(claim.Op, "place"), Json.Text(claim.Op, "value")) is { Length: > 0 } text ? text : "(citation only)";

    static string Selector(ProposalClaim claim) =>
        Json.Object(claim.Op, "match") is { } match && EntryText.Fact(Json.Text(match, "date"), Json.Text(match, "place"), Json.Text(match, "value")) is { Length: > 0 } text
            ? $" ({text})"
            : "";

    static int Year(string? date) => YearPattern().Match(date ?? "") is { Success: true } m ? int.Parse(m.Value) : 0;

    [GeneratedRegex(@"\d{4}")]
    private static partial Regex YearPattern();
}
