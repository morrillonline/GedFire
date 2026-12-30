using GedCore.Apply;

namespace GedCore.Drafting;

/// <summary>
/// The refusals a draft makes before compiling: a QUAY the evidence cannot support, a target name that is not the person's,
/// new people or families that are not declared consistently, and quotations that are not the record's. Without a lookup
/// only the rules the findings alone decide are checked, in the same words.
/// </summary>
internal static class DraftChecks
{
    /// <param name="notes">The biography's note entries, which cite the findings that support them; null when the findings are checked without their biography, as validate_finding checks one finding, so a biography finding's citing note is not yet required.</param>
    /// <param name="complete">False for a finding still open (draftGaps): a new person nothing links yet, or a finding with nothing to compile, is then not yet complete rather than wrong.</param>
    public static IEnumerable<string> Check(
        IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote>? notes, IDraftLookup? lookup, CitableFindings citable, bool complete = true)
    {
        var biography = notes;
        notes ??= [];
        // Each rule's refusals, in the order they are reported.
        IEnumerable<string>[] rules =
        [
            FindingErrors(findings, lookup),
            SourceRefErrors(findings, citable, lookup),
            PagelessErrors(findings, notes, citable),
            NewRecordErrors(findings, complete, lookup),
            RemovalErrors(findings, lookup),
            HeldLinkErrors(findings, lookup),
            NoteRecordErrors(findings, notes, lookup),
            CiteErrors(findings, notes, citable),
            PageCorrections.Errors(findings, notes, citable),
            complete ? EmptyFindingErrors(findings, notes) : [],
            biography is not null ? UncitedBiographyErrors(findings, biography) : [],
            NameErrors(findings, lookup),
            MissingRecordErrors(findings, lookup),
            ExcerptErrors(findings, notes, citable),
            GradeErrors(findings, notes, citable),
            RepeatableFacts.Errors(findings, lookup),
            SpouseFamilies.Errors(findings, lookup),
            FamilyEventPlacement.Errors(findings, lookup),
            ArgumentRules.Errors(findings, lookup),
        ];
        return rules.SelectMany(rule => rule);
    }

    // Per finding: the target's name, and each fact's QUAY against its ceiling.
    static IEnumerable<string> FindingErrors(IReadOnlyList<DraftFinding> findings, IDraftLookup? lookup)
    {
        for (int f = 0; f < findings.Count; f++)
        {
            var finding = findings[f];
            if (lookup is not null)
                foreach (var error in TargetNameErrors(finding, $"findings[{f}]", lookup)) yield return error;
            for (int i = 0; i < finding.Facts.Count; i++)
                if (QuayError(finding, finding.Facts[i].Quay, finding.Facts[i].Class, finding.Facts[i].Information, $"findings[{f}].facts[{i}].quay") is { } error)
                    yield return error;
        }
    }

    // A source named by xref must be one the document holds, under the title and author the finding gives,
    // so a mistyped xref cannot send its citations to another source.
    static IEnumerable<string> SourceRefErrors(IReadOnlyList<DraftFinding> findings, CitableFindings citable, IDraftLookup? lookup)
    {
        if (lookup is null) yield break;
        var labelled = findings.Select((f, i) => (Finding: f, Path: $"findings[{i}].source.ref"))
            .Concat(citable.CitedOnly.Select(f => (Finding: f, Path: $"finding \"{f.Id}\" source.ref")));
        foreach (var (finding, path) in labelled)
        {
            if (finding.Source.Ref is not { } named) continue;
            var source = lookup.SourceRecord(named);
            if (source is null)
                yield return $"{path} {named} is not a source in the document.";
            else if (!SourceTitles.SameCollection(source.Title, finding.Source.Name)
                     && !SourceTitles.SameCollection(source.Title, SourceTitles.Collection(finding.Source.Name)))
                yield return $"{path} {named} is titled \"{source.Title}\", not \"{finding.Source.Name}\"; give the source's own title as source.name, or correct source.ref.";
            else if (finding.Source.Author is { } author && !string.Equals(source.Author?.Trim(), author.Trim(), StringComparison.OrdinalIgnoreCase))
                yield return string.IsNullOrWhiteSpace(source.Author)
                    ? $"{path} {named} has no author, not \"{author}\"; remove source.author, or correct source.ref."
                    : $"{path} {named} has author \"{source.Author}\", not \"{author}\"; give the source's own author, or correct source.ref.";
        }
    }

    // A finding without a locator cites a held citation that has no page, so only a citeOnly fact may cite it.
    static IEnumerable<string> PagelessErrors(IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote> notes, CitableFindings citable)
    {
        const string Remedy = "a finding without source.locator can only add to a held citation that has no page, through a citeOnly fact";
        for (int f = 0; f < findings.Count; f++)
        {
            var finding = findings[f];
            if (finding.Source.Locator is null)
            {
                for (int i = 0; i < finding.Facts.Count; i++)
                    if (finding.Facts[i].CitesFinding && !finding.Facts[i].CiteOnly)
                        yield return $"findings[{f}].facts[{i}] cites its finding, which has no locator; {Remedy}.";
                for (int r = 0; r < finding.Relations.Count; r++)
                    if (finding.Relations[r].CitesFinding)
                        yield return $"findings[{f}].relations[{r}] cites its finding, which has no locator; {Remedy}.";
            }
            for (int i = 0; i < finding.Facts.Count; i++)
                for (int c = 0; c < finding.Facts[i].Cites.Count; c++)
                    if (!finding.Facts[i].CiteOnly && citable.Find(finding.Facts[i].Cites[c].Finding!) is { Source.Locator: null } cited)
                        yield return $"findings[{f}].facts[{i}].cites[{c}] cites finding \"{cited.Id}\", which has no locator; {Remedy}.";
            for (int r = 0; r < finding.Relations.Count; r++)
                for (int c = 0; c < finding.Relations[r].Cites.Count; c++)
                    if (citable.Find(finding.Relations[r].Cites[c].Finding!) is { Source.Locator: null } cited)
                        yield return $"findings[{f}].relations[{r}].cites[{c}] cites finding \"{cited.Id}\", which has no locator; {Remedy}.";
        }
        for (int n = 0; n < notes.Count; n++)
            for (int c = 0; c < notes[n].Cites.Count; c++)
                if (citable.Find(notes[n].Cites[c].Finding!) is { Source.Locator: null } cited)
                    yield return $"notes[{n}].cites[{c}] cites finding \"{cited.Id}\", which has no locator; {Remedy}.";
    }

    // A biography note is cited prose on a person; a withdrawal deletes a note a record already holds.
    static IEnumerable<string> NoteRecordErrors(IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote> notes, IDraftLookup? lookup)
    {
        var declared = findings.SelectMany(f => f.People).Select(p => p.Xref).ToHashSet(StringComparer.Ordinal);
        for (int n = 0; n < notes.Count; n++)
        {
            var note = notes[n];
            string path = $"notes[{n}]";
            if (note.IsWithdrawal)
            {
                if (Placeholder.IsPlaceholder(note.Record))
                    yield return $"{path}.record {note.Record} is a record this draft creates, so it holds no note to withdraw.";
                else if (lookup?.HasRecord(note.Record) == false)
                    yield return $"{path}.record {note.Record} is not a record in the document.";
                continue;
            }

            if (note.Cites.Count == 0)
                yield return $"{path} has no cites; a biography note cites the findings that support it.";
            if (Placeholder.IsPlaceholder(note.Record))
            {
                if (!declared.Contains(note.Record))
                    yield return $"{path}.record {note.Record} is not declared in any finding's people.";
                else if (note.Replace is not null)
                    yield return $"{path}.replace: {note.Record} is a person this draft creates, so it holds no note to replace.";
            }
            else if (lookup?.HasRecord(note.Record) is { } held)
            {
                if (!held) yield return $"{path}.record {note.Record} is not a record in the document.";
                else if (!lookup.HasPerson(note.Record)) yield return $"{path}.record {note.Record} is not a person; a biography note belongs on a person.";
            }
        }
    }
    // existingPeople and NAME fact records are checked, in person terms, by NameErrors.
    static IEnumerable<string> MissingRecordErrors(IReadOnlyList<DraftFinding> findings, IDraftLookup? lookup)
    {
        for (int f = 0; f < findings.Count; f++)
        {
            var nameRecords = findings[f].Facts.Select((fact, i) => (fact, i)).Where(x => x.fact.Tag == "NAME")
                .Select(x => $"facts[{x.i}].record").ToHashSet(StringComparer.Ordinal);
            foreach (var reference in DraftReferences.Of(findings[f]))
            {
                if (reference.IsPlaceholder || reference.Path.StartsWith("existingPeople[", StringComparison.Ordinal)
                    || nameRecords.Contains(reference.Path)) continue;
                if (lookup?.HasRecord(reference.Xref) == false)
                    yield return $"findings[{f}].{reference.Path} {reference.Xref} is not a record in the document.";
            }
        }
    }

    static IEnumerable<string> NameErrors(IReadOnlyList<DraftFinding> findings, IDraftLookup? lookup)
    {
        var referenced = findings.Select(f => f.Target.Xref)
            .Concat(findings.SelectMany(f => f.ExistingPeople))
            .Concat(findings.SelectMany(f => f.Relations).SelectMany(PeopleOf))
            .Concat(findings.SelectMany(f => f.People).Select(p => p.Xref))
            .ToHashSet(StringComparer.Ordinal);
        for (int f = 0; f < findings.Count; f++)
        {
            for (int p = 0; p < findings[f].ExistingPeople.Count; p++)
            {
                string xref = findings[f].ExistingPeople[p];
                if (Placeholder.IsPlaceholder(xref) || lookup?.HasPerson(xref) == false)
                    yield return $"findings[{f}].existingPeople[{p}] {xref} is not an existing person in the document.";
            }
            for (int i = 0; i < findings[f].Facts.Count; i++)
            {
                var fact = findings[f].Facts[i];
                if (fact.Tag != "NAME") continue;
                string path = $"findings[{f}].facts[{i}]";
                if (!referenced.Contains(fact.Record))
                    yield return $"{path}.record {fact.Record} is not referenced by the input's targets, existingPeople, people or relations.";
                else if (fact.Record != findings[f].Target.Xref && !Placeholder.IsPlaceholder(fact.Record)
                         && lookup?.HasPerson(fact.Record) == false)
                    yield return $"{path}.record {fact.Record} is not an existing person in the document.";
                if (fact.Value is null || fact.CiteOnly || fact.Withdraw is not null || fact.IsAlternateName) continue;
                if (fact.ReplacedCitations is "keep")
                    yield return $"{path}.replacedCitations cannot be keep for a NAME correction: the previous name's citations would then attest the new name. Leave it out to remove them.";
                string? heldSurname = lookup?.PersonSurname(fact.Record);
                string? newSurname = GedNamePayload.Split(fact.Value).Surname;
                if (heldSurname is not null && !string.Equals(Fold(heldSurname), Fold(newSurname ?? ""), StringComparison.OrdinalIgnoreCase)
                    && !fact.AllowSurnameChange)
                    yield return $"{path}.value changes the surname from \"{heldSurname}\" to \"{newSurname ?? ""}\"; set allowSurnameChange to true only for an intentional surname correction.";
            }
        }
    }

    /// <summary>The highest QUAY the source class and information class can support.</summary>
    public static int Ceiling(string sourceClass, string information) => sourceClass switch
    {
        "original" or "image copy" => information == "primary" ? 3 : 2,
        "derivative" => information == "primary" ? 2 : 1,
        "authored" => 1,
        _ => 0,
    };

    static string? QuayError(DraftFinding finding, int quay, string? factClass, string? factInformation, string path)
    {
        string cls = factClass ?? finding.Source.Class;
        string info = factInformation ?? finding.Source.Information;
        int ceiling = Ceiling(cls, info);
        return quay <= ceiling ? null
            : $"{path} is {quay}, but a {cls} source with {info} information supports at most {ceiling}.";
    }

    static IEnumerable<string> TargetNameErrors(DraftFinding finding, string path, IPersonNames names)
    {
        if (finding.Target.Name is not { } named || names.PersonName(finding.Target.Xref) is not { } actual) yield break;
        if (!string.Equals(Fold(named), Fold(actual), StringComparison.OrdinalIgnoreCase))
            yield return $"{path}.target.name \"{named}\" differs from the name \"{actual}\" recorded for {finding.Target.Xref}.";
    }

    static string Fold(string name) => string.Join(' ', name.Replace("/", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries));

    // A finding may exist only to be cited by a note or another finding's fact, or declare that a biography note will cite it.
    static IEnumerable<string> EmptyFindingErrors(IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote> notes)
    {
        var cited = CitedIds(findings, notes);
        for (int f = 0; f < findings.Count; f++)
        {
            var finding = findings[f];
            if (!finding.HasClaims && !finding.IsForBiography && !finding.IsDeadEnd && !cited.Contains(finding.Id))
                yield return $"findings[{f}] has no facts or relations, and no note or fact cites it.";
        }
    }

    // A finding's declared biography purpose is checked against the notes, not trusted.
    static IEnumerable<string> UncitedBiographyErrors(IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote> notes)
    {
        var cited = notes.SelectMany(n => n.Cites).Select(c => c.Finding).OfType<string>().ToHashSet(StringComparer.Ordinal);
        for (int f = 0; f < findings.Count; f++)
            if (findings[f].IsForBiography && !cited.Contains(findings[f].Id))
                yield return $"findings[{f}] has purpose \"{DraftFinding.BiographyPurpose}\", but no note entry cites finding \"{findings[f].Id}\".";
    }

    /// <summary>The ids of the findings the draft's notes, facts and relations cite.</summary>
    public static HashSet<string> CitedIds(IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote> notes) =>
        [.. findings.SelectMany(f => f.CitedIds).Concat(notes.SelectMany(n => n.Cites).Select(c => c.Finding).OfType<string>())];

    // A cite may name any finding, whatever its target, but a dead end; the cited finding lends its record and is graded by its source.
    static IEnumerable<string> CiteErrors(IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote> notes, CitableFindings citable)
    {
        foreach (var (owner, cite, path, citedBy) in Cites(findings, notes))
        {
            if (citedBy is not null && cite.Finding == owner!.Id)
                yield return $"{path}.finding \"{cite.Finding}\" is the {citedBy}'s own finding, which the {citedBy} already cites at its quay; a {citedBy}'s cites name other findings.";
            else if (citable.Cited(owner, cite) is not { } cited)
                yield return $"{path}.finding \"{cite.Finding}\" is not a finding of this draft, nor a finding file in or beside its folder ({cite.Finding}.json).";
            else if (cited.IsDeadEnd)
                yield return $"{path}.finding \"{cited.Id}\" is a dead end, a search that found nothing, which supports no fact, link or note and is never cited.";
            else if (QuayError(cited, cite.Quay, null, null, $"{path}.quay") is { } error)
                yield return error;
        }
    }

    // Every cite of the draft, with the finding that wrote it (none for a note), its path, and what cites its own finding
    // besides ("fact" or "relation"; null for a note, whose cites name the findings it rests on).
    public static IEnumerable<(DraftFinding? Owner, DraftCite Cite, string Path, string? CitedBy)> Cites(
        IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote> notes)
    {
        for (int f = 0; f < findings.Count; f++)
        {
            for (int i = 0; i < findings[f].Facts.Count; i++)
                for (int c = 0; c < findings[f].Facts[i].Cites.Count; c++)
                    yield return (findings[f], findings[f].Facts[i].Cites[c], $"findings[{f}].facts[{i}].cites[{c}]", "fact");
            for (int r = 0; r < findings[f].Relations.Count; r++)
                for (int c = 0; c < findings[f].Relations[r].Cites.Count; c++)
                    yield return (findings[f], findings[f].Relations[r].Cites[c], $"findings[{f}].relations[{r}].cites[{c}]", "relation");
        }
        for (int n = 0; n < notes.Count; n++)
            for (int c = 0; c < notes[n].Cites.Count; c++)
                yield return (null, notes[n].Cites[c], $"notes[{n}].cites[{c}]", null);
    }

    // A comment citing no source goes on the family of a link the tree already holds; it never creates the link.
    static IEnumerable<string> HeldLinkErrors(IReadOnlyList<DraftFinding> findings, IDraftLookup? lookup)
    {
        for (int f = 0; f < findings.Count; f++)
            for (int r = 0; r < findings[f].Relations.Count; r++)
            {
                var relation = findings[f].Relations[r];
                if (!relation.CommentaryOnly) continue;
                string path = $"findings[{f}].relations[{r}].commentaryOnly";
                if (PeopleOf(relation).Append(relation.Family).OfType<string>().FirstOrDefault(Placeholder.IsPlaceholder) is { } created)
                    yield return $"{path}: {created} is a record this draft creates, so the tree holds no link to comment on.";
                else if (lookup is not null && !HoldsLink(relation, lookup))
                    yield return $"{path}: the tree holds no {DescribeLink(relation)}; a comment citing no source goes only on a link the tree holds.";
            }
    }

    // A family the couple do not share is refused by SpouseFamilies, so a spouse link needs only some shared family here.
    static bool HoldsLink(DraftRelation relation, IDraftLookup lookup) => relation.Kind switch
    {
        DraftRelation.Child => lookup.IsChildOf(relation.Other, relation.Family!) != false,
        DraftRelation.Spouse => lookup.FamiliesOfCouple(relation.Person, relation.Other).Count > 0,
        _ => lookup.FamiliesAsChild(relation.Person)
            .Where(family => relation.Family is null || family == relation.Family)
            .Any(family => lookup.Partner(family, relation.Role == "father" ? "HUSB" : "WIFE")?.Xref == relation.Other),
    };

    static string DescribeLink(DraftRelation relation) => relation.Kind switch
    {
        DraftRelation.Child => $"link of {relation.Other} as a child of {relation.Family}",
        DraftRelation.Spouse => $"family of {relation.Person} and {relation.Other} as partners",
        _ => $"link of {relation.Other} as the {relation.Role} of {relation.Person}{(relation.Family is null ? "" : $" in {relation.Family}")}",
    };

    static IEnumerable<string> NewRecordErrors(IReadOnlyList<DraftFinding> findings, bool complete, IDraftLookup? lookup)
    {
        var declared = new Dictionary<string, DraftPerson>(StringComparer.Ordinal);
        var referenced = new HashSet<string>(StringComparer.Ordinal);

        for (int f = 0; f < findings.Count; f++)
        {
            for (int p = 0; p < findings[f].People.Count; p++)
            {
                var person = findings[f].People[p];
                string path = $"findings[{f}].people[{p}]";
                if (!Placeholder.IsPlaceholder(person.Xref))
                    yield return $"{path}.xref must be a new-record placeholder such as \"@NewI1@\", got \"{person.Xref}\".";
                else if (declared.TryGetValue(person.Xref, out var first) && first != person)
                    yield return $"{path}.xref {person.Xref} is declared with a different name or sex elsewhere in this draft.";
                declared[person.Xref] = person;
            }
        }

        for (int f = 0; f < findings.Count; f++)
        {
            var finding = findings[f];
            for (int r = 0; r < finding.Relations.Count; r++)
            {
                var relation = finding.Relations[r];
                string path = $"findings[{f}].relations[{r}]";
                foreach (string xref in PeopleOf(relation))
                {
                    referenced.Add(xref);
                    if (Placeholder.IsPlaceholder(xref) && !declared.ContainsKey(xref))
                        yield return $"{path} names {xref}, which is not declared in any finding's people.";
                }
                if (relation.Kind == DraftRelation.Spouse && relation.Family is null && PeopleOf(relation).Any(declared.ContainsKey))
                    yield return $"{path}.family is required when a partner is new: give a new family xref such as \"@NewF1@\".";
                foreach (var (xref, role) in PartnersOf(relation))
                    if (declared.TryGetValue(xref, out var partner) && partner.Sex is null)
                        yield return $"{path} places {xref} as {role}, so its people entry needs sex (M or F) to type the role.";
                if (relation.CitesFinding && QuayError(finding, relation.Quay, null, null, $"{path}.quay") is { } error) yield return error;
            }

            for (int i = 0; i < finding.Facts.Count; i++)
            {
                string record = finding.Facts[i].Record;
                if (Placeholder.IsPlaceholder(record) && !declared.ContainsKey(record) && !AnyFamilyRef(findings, record))
                    yield return $"findings[{f}].facts[{i}].record {record} is neither a declared new person nor a family named by a relation.";
            }
        }

        if (!complete) yield break;
        string? firstPerson = FirstPerson.Of(findings, lookup);
        string emptyTree = lookup?.HoldsPeople == false ? "; the tree holds no one, so only its first person may stand unlinked" : "";
        foreach (string xref in declared.Keys.Where(x => !referenced.Contains(x) && x != firstPerson))
            yield return $"{xref} is declared in people but no relation links it to the tree{emptyTree}.";
    }

    // A link can only be removed from a family that already exists and lists the child; otherwise the removal would silently do nothing.
    static IEnumerable<string> RemovalErrors(IReadOnlyList<DraftFinding> findings, IDraftLookup? lookup)
    {
        for (int f = 0; f < findings.Count; f++)
            for (int r = 0; r < findings[f].Relations.Count; r++)
            {
                var relation = findings[f].Relations[r];
                string path = $"findings[{f}].relations[{r}]";
                if (HeldRecordError(relation, path, lookup) is { } missing) yield return missing;
                if (relation.Kind == DraftRelation.UnlinkChild)
                    foreach (var error in LeavesFamilyErrors(relation, relation.Family!, $"{path}.family", lookup)) yield return error;
                if (relation.Kind == DraftRelation.Child && relation.From is { } from)
                {
                    if (from == relation.Family) yield return $"{path}.from is the family the child joins; a move needs two different families.";
                    else foreach (var error in LeavesFamilyErrors(relation, from, $"{path}.from", lookup)) yield return error;
                }
            }
    }

    // A removal of what the tree does not hold would silently do nothing.
    static string? HeldRecordError(DraftRelation relation, string path, IDraftLookup? lookup)
    {
        if (relation.Kind is not (DraftRelation.UnlinkSpouse or DraftRelation.DeleteFamily or DraftRelation.DeletePerson or DraftRelation.Merge))
            return null;
        var named = new[] { relation.Person, relation.Other, relation.Family }.OfType<string>().Where(x => x.Length > 0).ToList();
        if (named.FirstOrDefault(Placeholder.IsPlaceholder) is { } created)
            return $"{path}: {created} is a record this draft creates, so there is nothing to remove.";
        if (lookup is null) return null;

        return relation.Kind switch
        {
            DraftRelation.UnlinkSpouse when !lookup.FamiliesOfCouple(relation.Person, relation.Other).Contains(relation.Family!) =>
                $"{path}: {relation.Person} and {relation.Other} are not partners in {relation.Family}, so nothing would be removed.",
            DraftRelation.DeleteFamily when lookup.IsFamily(relation.Family!) == false =>
                $"{path}.family: {relation.Family} is not a family in the document.",
            DraftRelation.DeletePerson when !lookup.HasPerson(relation.Person) =>
                $"{path}.person: {relation.Person} is not a person in the document.",
            DraftRelation.Merge when relation.Person == relation.Other => $"{path}: survivor and duplicate are the same record.",
            DraftRelation.Merge when !(lookup.HasPerson(relation.Person) && lookup.HasPerson(relation.Other))
                                     && !(lookup.IsFamily(relation.Person) == true && lookup.IsFamily(relation.Other) == true) =>
                $"{path}: {relation.Person} and {relation.Other} must be two people, or two families, in the document.",
            _ => null,
        };
    }

    static IEnumerable<string> LeavesFamilyErrors(DraftRelation relation, string family, string path, IDraftLookup? lookup)
    {
        if (Placeholder.IsPlaceholder(family))
            yield return $"{path} {family} is a family this draft creates, so there is no existing link to remove.";
        else if (Placeholder.IsPlaceholder(relation.Other))
            yield return $"{path}: {relation.Other} is a new person, so there is no existing link to remove.";
        else if (lookup?.IsChildOf(relation.Other, family) == false)
            yield return $"{path}: {relation.Other} is not a child of {family}, so nothing would be removed.";
    }

    static IEnumerable<string> PeopleOf(DraftRelation relation) =>
        new[] { relation.Person, relation.Other, relation.Husb, relation.Wife }.OfType<string>().Where(x => x.Length > 0);

    // The people a relation gives a partner's or parent's role, which only their sex can type.
    static IEnumerable<(string Xref, string Role)> PartnersOf(DraftRelation relation)
    {
        if (relation.Kind == DraftRelation.Spouse) yield return (relation.Other, "spouse");
        if (relation.Kind == DraftRelation.Parent) yield return (relation.Other, "parent");
        if (relation.Kind == DraftRelation.Child)
        {
            if (relation.Husb is { } husb) yield return (husb, "husb");
            if (relation.Wife is { } wife) yield return (wife, "wife");
        }
    }

    // A citation quotes the record: an excerpt must be the finding's extract, or part of it, word for word.
    static IEnumerable<string> ExcerptErrors(IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote> notes, CitableFindings citable)
    {
        for (int f = 0; f < findings.Count; f++)
        {
            var finding = findings[f];
            string path = $"findings[{f}]";
            for (int i = 0; i < finding.Facts.Count; i++)
                if (NotQuoted(finding.Facts[i].Excerpt, finding)) yield return $"{path}.facts[{i}].excerpt is not part of the finding's extract; an excerpt quotes the extract word for word.";
            for (int r = 0; r < finding.Relations.Count; r++)
                if (NotQuoted(finding.Relations[r].Excerpt, finding)) yield return $"{path}.relations[{r}].excerpt is not part of the finding's extract; an excerpt quotes the extract word for word.";
        }
        foreach (var (owner, cite, path, _) in Cites(findings, notes))
            if (citable.Cited(owner, cite) is { } cited && NotQuoted(cite.Excerpt, cited))
                yield return $"{path}.excerpt is not part of the extract of finding \"{cited.Id}\"; an excerpt quotes the extract word for word.";
    }

    static bool NotQuoted(string? excerpt, DraftFinding finding) =>
        excerpt is not null && !finding.Extract.Contains(excerpt, StringComparison.Ordinal);

    // The same quoted text becomes one citation, which carries one QUAY. A finding that is only cited grades its text by its
    // own claims; a conflict is reported on the drafted claim, never on the cited finding, which is checked on its own.
    static IEnumerable<string> GradeErrors(IReadOnlyList<DraftFinding> findings, IReadOnlyList<DraftNote> notes, CitableFindings citable)
    {
        foreach (var quoted in GradedTexts.Of(findings, notes, citable).GroupBy(c => (c.Finding, c.Text)))
        {
            var first = quoted.First();
            foreach (var other in quoted.Where(c => c.Quay != first.Quay && c.Drafted))
                yield return $"{other.Path}.quay is {other.Quay}, but {first.Path} cites the same text of finding \"{first.Finding}\" at {first.Quay}; one quoted text carries one grade, so give the differently graded claim its own excerpt.";
        }
    }

    static bool AnyFamilyRef(IReadOnlyList<DraftFinding> findings, string family) =>
        findings.SelectMany(f => f.Relations).Any(r => r.Family == family);
}
