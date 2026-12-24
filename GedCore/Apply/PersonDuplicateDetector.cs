using GedCore.Matching;

namespace GedCore.Apply;

// New-person duplicate detection: for every person-creation placeholder in
// the selected changeset, gather the evidence the changeset itself supplies,
// score it with the same PersonMatchCore find_person uses, and reject the
// whole changeset before any mutation on a high-confidence existing match.
// Runs once every op's Validate has populated ResolutionContext.Placeholders,
// so evidence from ops after the creating PersonRef is seen too.

internal static class PersonDuplicateDetector
{
    // A confident single match at or above this score is treated as the same
    // person, not a namesake.
    const double DuplicateScoreFloor = 90.0;

    static readonly Lazy<NicknameDirectory> Nicknames = new(NicknameDirectory.LoadEmbedded);
    static readonly PersonMatchCore MatchCore = new();

    /// <summary>
    /// Append one error per person-creation placeholder that resolves to a
    /// high-confidence existing match, or that carries conflicting scalar
    /// birth evidence across occurrences. Read-only: never mutates
    /// <paramref name="doc"/>. <paramref name="log"/>, when supplied, gets one
    /// line per match the changeset itself acknowledged via
    /// <c>notDuplicateOf</c> instead of erroring.
    /// </summary>
    public static void Check(
        GedDocument doc, ResolutionContext ctx, IReadOnlyList<ChangeOp> selectedOps, List<string> errors,
        List<string>? log = null)
    {
        var tokens = ctx.Placeholders.PersonTokens().ToList();
        if (tokens.Count == 0) return;

        var evidence = new Dictionary<string, PersonEvidence>(StringComparer.Ordinal);
        foreach (var token in tokens)
        {
            var (gathered, conflict) = GatherEvidence(ctx, selectedOps, token, new DocumentRelatives(doc));
            if (conflict is not null) { errors.Add(conflict); continue; }
            evidence[token] = gathered;
        }
        if (evidence.Count == 0) return;

        var realCandidates = PersonRecordIndex.Build(doc);

        foreach (var (token, self) in evidence)
        {
            var provisional = evidence
                .Where(kv => kv.Key != token)
                .Select(kv => PersonRecordIndex.ToProvisionalCandidate(kv.Key, kv.Value));
            // A candidate that is this same token's own already-linked parent
            // (or, symmetrically, any other real person this op names as an
            // acknowledged non-duplicate) never participates -- see
            // GatherEvidence's ExcludedRealXrefs.
            var candidates = realCandidates
                .Where(c => !self.ExcludedRealXrefs.Contains(c.Id))
                .Concat(provisional)
                .ToList();

            EventHint? birth = self.BirthYear is not null || self.BirthPlace is not null
                ? new EventHint(self.BirthYear, self.BirthPlace)
                : null;
            ParentsHint? parents = self.FatherName is not null || self.MotherName is not null
                ? new ParentsHint(self.FatherName, self.MotherName)
                : null;
            SpouseHint? spouse = self.SpouseName is not null
                ? new SpouseHint(self.SpouseName)
                : null;
            bool? isMale = self.Sex switch { "M" => true, "F" => false, _ => null };
            var hints = new MatchHints(Birth: birth, Parents: parents, Spouse: spouse, IsMale: isMale);
            var outcome = MatchCore.Match(
                candidates, self.Name, hints, Nicknames.Value, maxResults: 1, forDuplicateDetection: true);

            if (outcome.PersonMatchType == PersonMatchType.Single && outcome.Matches[0].FinalScore >= DuplicateScoreFloor)
            {
                var match = outcome.Matches[0];
                if (self.NotDuplicateOf.Contains(match.Id))
                {
                    log?.Add($"{token}: match against {match.Id} (score {match.FinalScore:0.0}) " +
                             "acknowledged via notDuplicateOf; creation proceeds");
                    continue;
                }

                errors.Add(
                    $"{token}: a high-confidence match already exists for \"{self.Name}\" — {match.Id} " +
                    $"(score {match.FinalScore:0.0}); remove the creation request, reference the " +
                    "existing person instead of creating a new one, or add " +
                    $"\"notDuplicateOf\": [\"{match.Id}\"] to acknowledge they are different people");
            }
        }
    }

    static bool Creates(ChangeOp op, string token) => op switch
    {
        CreateOrUpdateSpouseOp spouse => spouse.Spouse.Xref == token,
        CreateOrUpdateChildOp child => child.Child.Xref == token,
        CreateOrUpdateParentOp parent => parent.Parent.Xref == token,
        _ => false,
    };

    // Evidence gathering: the inline name is the query; a supplied birth
    // fact contributes year/place; relationship ops collect spouse/parent
    // names that resolve in the pre-apply document, kept only when exactly
    // one distinct name was found for that slot.

    static (PersonEvidence Evidence, string? ConflictError) GatherEvidence(
        ResolutionContext ctx, IReadOnlyList<ChangeOp> selectedOps, string token, IExistingRelatives held)
    {
        var tree = new RelativesAfterUnlinks(held);
        string? name = null;
        string? sex = null;
        int? birthYear = null;
        string? birthPlace = null;
        var spouseNames = new HashSet<string>(StringComparer.Ordinal);
        var fatherNames = new HashSet<string>(StringComparer.Ordinal);
        var motherNames = new HashSet<string>(StringComparer.Ordinal);
        var excludedXrefs = new HashSet<string>(StringComparer.Ordinal);
        var notDuplicateOf = new HashSet<string>(StringComparer.Ordinal);
        var conflicts = new List<string>();

        void ObserveBirth(IReadOnlyList<InlineFact> facts)
        {
            foreach (var fact in facts.Where(f => f.Fact == "BIRT"))
            {
                int parsedYear = GedDate.ParseYear(fact.Value?.Date);
                if (parsedYear != 0)
                {
                    if (birthYear is int existingYear && existingYear != parsedYear)
                        conflicts.Add($"{token}: conflicting birth year in this changeset " +
                                       $"('{existingYear}' vs '{parsedYear}')");
                    birthYear ??= parsedYear;
                }
                string? place = fact.Value?.Place;
                if (!string.IsNullOrWhiteSpace(place))
                {
                    if (birthPlace is string existingPlace && existingPlace != place)
                        conflicts.Add($"{token}: conflicting birth place in this changeset " +
                                       $"('{existingPlace}' vs '{place}')");
                    birthPlace ??= place;
                }
            }
        }

        void ObservePersonRef(PersonRef p)
        {
            if (p.Xref != token) return;
            name ??= p.Name;
            sex ??= p.Sex;
            ObserveBirth(p.Facts);
        }

        // A name that resolves in the pre-apply document only -- a sibling
        // placeholder is not itself evidence (its own evidence is gathered
        // and represented as a separate provisional candidate instead).
        string? ResolveRealName(string? xref) =>
            xref is not null && !Placeholder.IsPlaceholder(xref) && ctx.Existing(xref) is { } rec
                ? rec.FirstChild("NAME")?.FullValue()
                : null;

        void AddSpouse(string? realName)
        {
            if (!string.IsNullOrWhiteSpace(realName))
                spouseNames.Add(PersonNameNormalizer.Normalize(realName));
        }

        void AddParent(HashSet<string> names, string? realName)
        {
            if (!string.IsNullOrWhiteSpace(realName))
            names.Add(PersonNameNormalizer.Normalize(realName));
        }

        // A real xref (not a placeholder, not @VOID@) named as a parent this
        // token is being linked under is excluded from candidacy entirely --
        // a child's own already-linked parent in the same family is never a
        // plausible duplicate of that child, no matter how the name scores.
        void AddExcluded(string? xref)
        {
            if (xref is not null && xref != GedRecord.VoidPointer && !Placeholder.IsPlaceholder(xref))
                excludedXrefs.Add(xref);
        }

        foreach (var op in selectedOps)
        {
            tree.Observe(op);
            if (Creates(op, token)) excludedXrefs.UnionWith(tree.Replaced(op));
            switch (op)
            {
                case CreateOrUpdateSpouseOp spouseOp:
                    ObservePersonRef(spouseOp.Spouse);
                    if (spouseOp.Spouse.Xref == token)
                    {
                        AddSpouse(ResolveRealName(spouseOp.Person));
                        notDuplicateOf.UnionWith(spouseOp.NotDuplicateOf);
                    }
                    if (spouseOp.Person == token)
                        AddSpouse(spouseOp.Spouse.IsInline ? null : ResolveRealName(spouseOp.Spouse.Xref));
                    break;

                case CreateOrUpdateChildOp childOp:
                    ObservePersonRef(childOp.Child);
                    if (childOp.Child.Xref == token)
                    {
                        notDuplicateOf.UnionWith(childOp.NotDuplicateOf);
                        string? husb = childOp.Husb;
                        string? wife = childOp.Wife;
                        if (husb is null && wife is null
                            && !Placeholder.IsPlaceholder(childOp.Family) && ctx.Existing(childOp.Family) is { } fam)
                        {
                            husb = fam.FirstChild("HUSB")?.Value;
                            wife = fam.FirstChild("WIFE")?.Value;
                        }
                        AddParent(fatherNames, ResolveRealName(husb));
                        AddParent(motherNames, ResolveRealName(wife));
                        AddExcluded(husb);
                        AddExcluded(wife);
                    }
                    break;

                case CreateOrUpdateParentOp parentOp:
                    ObservePersonRef(parentOp.Parent);
                    if (parentOp.Parent.Xref == token)
                    {
                        notDuplicateOf.UnionWith(parentOp.NotDuplicateOf);
                        GedRecord? fam = parentOp.Family is { } f && !Placeholder.IsPlaceholder(f)
                            ? ctx.Existing(f)
                            : null;
                        if (fam is null && !Placeholder.IsPlaceholder(parentOp.Person)
                            && ctx.Existing(parentOp.Person) is { } childRec)
                        {
                            var famcs = childRec.ChildrenByTag("FAMC").Select(f => f.Value).ToList();
                            if (famcs.Count == 1) fam = ctx.Existing(famcs[0]);
                        }
                        string otherRoleTag = parentOp.Role == "father" ? "WIFE" : "HUSB";
                        AddSpouse(ResolveRealName(fam?.FirstChild(otherRoleTag)?.Value));
                    }
                    break;

                case CreateOrUpdatePersonOp personOp:
                    ObservePersonRef(personOp.Person);
                    break;

                // A later op in the same changeset can also assert the new
                // person's birth fact, not only the creating PersonRef's own.
                case CreateOrUpdateVitalOp { Fact: "BIRT" } vitalOp when vitalOp.Record == token:
                    ObserveBirth([new InlineFact("BIRT", vitalOp.Value, [])]);
                    break;
            }
        }

        if (conflicts.Count > 0)
            return (default, string.Join("; ", conflicts));

        string? spouseHint = spouseNames.Count == 1 ? spouseNames.Single() : null;
        string? fatherHint = fatherNames.Count == 1 ? fatherNames.Single() : null;
        string? motherHint = motherNames.Count == 1 ? motherNames.Single() : null;

        return (new PersonEvidence(
            name ?? "", sex, birthYear, birthPlace, spouseHint, fatherHint, motherHint,
            excludedXrefs, notDuplicateOf), null);
    }
}

/// <summary>
/// One person-creation placeholder's gathered duplicate-detection evidence.
/// Relationship names are already normalized with
/// <see cref="PersonNameNormalizer"/>; <see cref="BirthPlace"/> is raw free
/// text, normalized the same way <see cref="MatchHints"/> place hints are.
/// <see cref="ExcludedRealXrefs"/> are real xrefs that can never be a
/// duplicate candidate for this token (its own already-linked parent, or the relative it replaces);
/// <see cref="NotDuplicateOf"/> are real xrefs the changeset itself
/// acknowledged, via <c>notDuplicateOf</c>, are a different person despite
/// scoring as a match.
/// </summary>
internal readonly record struct PersonEvidence(
    string Name,
    string? Sex,
    int? BirthYear,
    string? BirthPlace,
    string? SpouseName,
    string? FatherName,
    string? MotherName,
    IReadOnlySet<string> ExcludedRealXrefs,
    IReadOnlySet<string> NotDuplicateOf);
