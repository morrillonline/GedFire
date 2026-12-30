using System.Text.Json.Nodes;
using GedCore.Apply;
using static GedCore.Drafting.ItemDrafting.DraftOps;

namespace GedCore.Drafting.ItemDrafting;

/// <summary>
/// Drafts the relationship ops of an item: the links that create new people and families, and the removals of
/// existing links. A person the changeset creates is declared once in the item's people; every op names it by xref.
/// </summary>
internal sealed class RelationOpDrafter(IReadOnlyDictionary<string, DraftPerson> newPeople, IExistingRelatives tree)
{
    readonly HashSet<string> _plannedFamilies = new(StringComparer.Ordinal);

    // The new people the current item's relationship ops name, in the order first named.
    readonly List<string> _itemPeople = [];

    public void BeginItem() => _itemPeople.Clear();

    /// <summary>The declarations of the people the item's ops name, or null when it names none.</summary>
    public JsonArray? PeopleDeclarations() =>
        _itemPeople.Count > 0 ? new JsonArray([.. _itemPeople.Select(Declaration)]) : null;

    /// <summary>One op per distinct link; findings that state the same link share one op, citing each of them.</summary>
    public List<JsonObject> LinkOps(
        IEnumerable<AssertedRelation> relations, IReadOnlyList<DraftFinding> group, CitationSet citations, List<DraftDecision> decisions)
    {
        var comments = group.SelectMany(f => f.Relations.Where(r => r.CommentaryOnly).Select(r => new AssertedRelation(f, r, null)));
        var links = relations.Concat(comments)
            .GroupBy(r => (r.Relation.Kind, r.Relation.Person, r.Relation.Other, r.Relation.Family, r.Relation.Role))
            .Select(link => LinkOp([.. link], citations, decisions)).ToList();
        ShareFamilyCitations(links);
        return links;
    }

    // Links come out after the ones the item adds, so a moved child is in its new family before it leaves the old one.
    // A removal op carries no citation; a plain unlink is flagged so the author records the evidence in a cited note.
    public IEnumerable<JsonObject> RemovalOps(IReadOnlyList<DraftFinding> group, List<DraftDecision> decisions)
    {
        var removals = new Dictionary<string, (JsonObject Op, List<string> Findings)>();
        foreach (var finding in group)
            foreach (var relation in finding.Relations.Where(r => r.IsRemoval && !RecordOpDrafter.Drafts(r) || r.From is not null))
            {
                if (RemovalOp(relation) is not { } op)
                {
                    decisions.Add(new DraftDecision(DraftDecisionKinds.Open,
                        $"the tree holds no single {relation.Role} of {relation.Person} to remove, so nothing was drafted; " +
                        "name the family if the person is a child of more than one", [finding.Id]));
                    continue;
                }
                if (removals.TryGetValue(op.ToJsonString(), out var known))
                {
                    known.Findings.Add(finding.Id);
                    continue;
                }

                removals[op.ToJsonString()] = (op, [finding.Id]);
                if (relation.IsRemoval)
                    decisions.Add(new DraftDecision(DraftDecisionKinds.Open,
                        $"{DescribeRemoval(relation)} cites nothing in the tree; confirm the finding's evidence in review. The removed link is not recorded in a note", [finding.Id]));
            }
        return removals.Values.Select(r => Backed(r.Op, r.Findings));
    }

    /// <summary>The op that creates the tree's first person, declared in the item's people like any person a link creates.</summary>
    public JsonObject FirstPersonOp(string xref, IEnumerable<string> findings) =>
        Backed(new JsonObject { ["op"] = "createOrUpdatePerson", ["person"] = PersonRef(xref) }, findings);

    JsonNode Declaration(string xref)
    {
        var person = newPeople[xref];
        var declaration = new JsonObject { ["xref"] = xref, ["name"] = person.Name };
        if (person.Sex is not null) declaration["sex"] = person.Sex;
        return declaration;
    }

    JsonObject LinkOp(List<AssertedRelation> link, CitationSet citations, List<DraftDecision> decisions)
    {
        var relation = link[0].Relation with
        {
            Husb = link.Select(l => l.Relation.Husb).FirstOrDefault(x => x is not null),
            Wife = link.Select(l => l.Relation.Wife).FirstOrDefault(x => x is not null),
            NotDuplicateOf = [.. link.SelectMany(l => l.Relation.NotDuplicateOf).Distinct()],
        };
        var op = relation.Kind switch
        {
            DraftRelation.Spouse => new JsonObject
            {
                ["op"] = "createOrUpdateSpouse", ["person"] = relation.Person, ["spouse"] = PersonRef(relation.Other),
            },
            DraftRelation.Child => new JsonObject
            {
                ["op"] = "createOrUpdateChild", ["family"] = relation.Family, ["child"] = PersonRef(relation.Other),
            },
            _ => new JsonObject
            {
                ["op"] = "createOrUpdateParent", ["person"] = relation.Person, ["role"] = relation.Role, ["parent"] = PersonRef(relation.Other),
            },
        };

        if (relation.Kind == DraftRelation.Child) AddFamilySeed(op, relation, link[0].Finding, decisions);
        else if (relation.Family is not null) op["family"] = relation.Family;
        if (relation.Family is not null && Placeholder.IsPlaceholder(relation.Family)) _plannedFamilies.Add(relation.Family);

        if (relation.NotDuplicateOf.Count > 0) op["notDuplicateOf"] = new JsonArray([.. relation.NotDuplicateOf.Select(x => (JsonNode)x)]);
        var cites = citations.WithCommentary(link.Where(l => l.Cite is not null).Select(l => (l.Cite!, l.Relation.Commentary)));
        cites.AddRange(link.Where(l => l.Relation.CommentaryOnly).Select(l => l.Relation.Commentary!.Trim()).Distinct().Select(CommentaryCitation));
        AttachCitations(op, cites, "familyCitations");
        return Backed(op, link.Select(l => l.Finding.Id));
    }

    // One source, page and grade is one citation on a family, which the item's links may each cite. Every op writing that
    // page carries all its grades and all their commentary, so whichever op applies last changes nothing already written.
    static void ShareFamilyCitations(List<JsonObject> relationOps)
    {
        var pages = relationOps
            .Where(op => op["family"] is not null && op["familyCitations"] is not null)
            .SelectMany(op => op["familyCitations"]!.AsArray().Select(c => (Op: op, Citation: c!.AsObject())))
            .Where(x => (string?)x.Citation["source"] != DraftReferences.Void)
            .GroupBy(x => ((string?)x.Op["family"], Source: (string?)x.Citation["source"], Page: (string?)x.Citation["page"]))
            .ToList();
        foreach (var page in pages)
        {
            var grades = page.GroupBy(x => (int?)x.Citation["quay"]).ToList();
            foreach (var grade in grades) JoinCommentary([.. grade.Select(x => x.Citation)]);
            foreach (var op in page.Select(x => x.Op).Distinct())
                AddMissingGrades(op["familyCitations"]!.AsArray(), [.. grades.Select(g => g.First().Citation)]);
        }
    }

    static void JoinCommentary(List<JsonObject> copies)
    {
        var comments = copies.Select(c => (string?)c["commentary"]).OfType<string>().Distinct().ToList();
        comments = [.. comments.Where(c => !comments.Any(other => other != c && other.Contains(c, StringComparison.Ordinal)))];
        if (comments.Count == 0) return;
        foreach (var copy in copies) copy["commentary"] = string.Join(" ", comments);
    }

    static void AddMissingGrades(JsonArray citations, List<JsonObject> grades)
    {
        static (string?, string?, int?) Key(JsonNode c) => ((string?)c["source"], (string?)c["page"], (int?)c["quay"]);
        var carried = citations.Select(c => Key(c!)).ToHashSet();
        foreach (var missing in grades.Where(g => !carried.Contains(Key(g))))
            citations.Add(missing.DeepClone());
    }

    // HUSB/WIFE seed a family only at its creation; a later op on the same family must not repeat them.
    void AddFamilySeed(JsonObject op, DraftRelation relation, DraftFinding finding, List<DraftDecision> decisions)
    {
        bool creates = Placeholder.IsPlaceholder(relation.Family) && !_plannedFamilies.Contains(relation.Family!);
        if (creates)
        {
            if (relation.Husb is not null) op["husb"] = relation.Husb;
            if (relation.Wife is not null) op["wife"] = relation.Wife;
        }
        else if (relation.Husb is not null || relation.Wife is not null)
            decisions.Add(new DraftDecision(DraftDecisionKinds.DroppedSeed,
                $"{relation.Family} already exists or is created by an earlier op, so husb/wife were left off the child op for {relation.Other}", [finding.Id]));
        op["family"] = relation.Family;
    }

    JsonNode PersonRef(string xref)
    {
        if (newPeople.ContainsKey(xref) && !_itemPeople.Contains(xref)) _itemPeople.Add(xref);
        return xref;
    }

    JsonObject? RemovalOp(DraftRelation relation)
    {
        if (relation.Kind == DraftRelation.UnlinkSpouse)
            return new JsonObject { ["op"] = "deleteSpouse", ["person"] = relation.Person, ["spouse"] = relation.Other, ["family"] = relation.Family };
        if (relation.Kind != DraftRelation.UnlinkParent)
            return new JsonObject { ["op"] = "deleteChild", ["family"] = relation.Kind == DraftRelation.UnlinkChild ? relation.Family : relation.From, ["child"] = relation.Other };

        // Without the parent named, the op would remove whoever an earlier op of the item has just linked in the role.
        if (HeldParent(relation) is not { } parent) return null;
        var op = new JsonObject { ["op"] = "deleteParent", ["person"] = relation.Person, ["role"] = relation.Role, ["parent"] = parent };
        if (relation.Family is not null) op["family"] = relation.Family;
        return op;
    }

    string? HeldParent(DraftRelation relation)
    {
        string? family = relation.Family ?? (tree.FamiliesAsChild(relation.Person) is [var only] ? only : null);
        return family is null ? null : tree.Partner(family, relation.Role == "father" ? "HUSB" : "WIFE")?.Xref;
    }

    static string DescribeRemoval(DraftRelation relation) => relation.Kind switch
    {
        DraftRelation.UnlinkParent => $"removing the {relation.Role} of {relation.Person}",
        DraftRelation.UnlinkSpouse => $"unlinking {relation.Person} and {relation.Other} in {relation.Family}",
        _ => $"removing {relation.Other} from {relation.Family}",
    };
}
