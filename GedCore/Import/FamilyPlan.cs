namespace GedCore.Import;

/// <summary>
/// Decides each source family and who is held. A family with an ambiguous or held partner is skipped, and every new
/// person in it is held, since where that person belongs hangs on the undecided one. Every other family matches the
/// master family with exactly the same partners, so it is never duplicated; one with a new partner is new. A new family
/// is written only when it relates at least two people the import writes.
/// </summary>
internal sealed class FamilyPlan
{
    public const string Matched = "matched";
    public const string New = "new";
    public const string Skipped = "skipped";

    readonly IReadOnlyDictionary<string, PersonDecision> _people;

    FamilyPlan(IReadOnlyDictionary<string, PersonDecision> people) => _people = people;

    /// <summary>Held person → why.</summary>
    public Dictionary<string, string> Held { get; } = new(StringComparer.Ordinal);

    /// <summary>Source family → its outcome, master family when matched, and reason when skipped.</summary>
    public Dictionary<string, (string Outcome, string? Master, string? Reason)> Families { get; } = new(StringComparer.Ordinal);

    public PersonDecision DecisionFor(string person) => _people.GetValueOrDefault(person) ?? PersonDecision.NewPerson;

    /// <summary>True when the import writes this person: matched, or new and not held.</summary>
    public bool Writes(string person) =>
        !Held.ContainsKey(person) && DecisionFor(person).Outcome != PersonOutcome.Ambiguous;

    public static FamilyPlan Build(GedDocument master, GedDocument source, IReadOnlyDictionary<string, PersonDecision> people)
    {
        var plan = new FamilyPlan(people);
        var families = source.Records.Where(r => r.Tag == "FAM" && r.Xref is not null).ToList();
        plan.HoldDependents(families);
        var index = new MasterFamilies(master);
        foreach (var family in families.Where(f => !plan.Families.ContainsKey(f.Xref!)))
            plan.Families[family.Xref!] = plan.Decide(family, index);
        return plan;
    }

    void HoldDependents(List<GedRecord> families)
    {
        bool Undecided(string person) => Held.ContainsKey(person) || DecisionFor(person).Outcome == PersonOutcome.Ambiguous;

        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (var family in families.Where(f => !Families.ContainsKey(f.Xref!)))
            {
                if (Partners(family).FirstOrDefault(Undecided) is not { } partner) continue;
                string why = DecisionFor(partner).Outcome == PersonOutcome.Ambiguous ? "ambiguous" : "held";
                Families[family.Xref!] = (Skipped, null, $"partner {partner} is {why}");
                foreach (string member in Partners(family).Concat(Children(family)))
                    if (DecisionFor(member).Outcome == PersonOutcome.New)
                        Held.TryAdd(member, $"depends on {partner}, who is {why}, through family {family.Xref}");
                changed = true;
            }
        }
    }

    (string, string?, string?) Decide(GedRecord family, MasterFamilies index)
    {
        var partners = Partners(family).ToList();
        int written = partners.Concat(Children(family)).Distinct().Count(Writes);
        bool anyNewPartner = partners.Any(p => DecisionFor(p).Outcome == PersonOutcome.New);

        if (!anyNewPartner)
        {
            var found = partners.Count > 0
                ? index.WithPartners(partners.Select(p => DecisionFor(p).MasterXref!))
                : index.PartnerlessWithChild(Children(family).Select(c => DecisionFor(c)).Where(d => d.Outcome == PersonOutcome.Matched).Select(d => d.MasterXref!));
            if (found.Count == 1) return (Matched, found[0], null);
            if (found.Count > 1) return (Skipped, null, $"{found.Count} master families ({string.Join(", ", found)}) have the same partners");
        }
        return written >= 2 ? (New, null, null) : (Skipped, null, "it relates fewer than two people the import writes");
    }

    public static IEnumerable<string> Partners(GedRecord family) => Pointers(family, "HUSB", "WIFE");

    public static IEnumerable<string> Children(GedRecord family) => Pointers(family, "CHIL");

    static IEnumerable<string> Pointers(GedRecord family, params string[] tags) =>
        family.Children.Where(c => tags.Contains(c.Tag) && c.IsPointerValue && !c.IsVoidPointer).Select(c => c.Value);

    /// <summary>The master's families, found by their partners or, with none, by a child.</summary>
    sealed class MasterFamilies
    {
        readonly ILookup<string, string> _byPartners;
        readonly ILookup<string, string> _partnerlessByChild;

        public MasterFamilies(GedDocument master)
        {
            var families = master.Records.Where(r => r.Tag == "FAM" && r.Xref is not null).ToList();
            _byPartners = families.Where(f => Partners(f).Any()).ToLookup(f => Key(Partners(f)), f => f.Xref!, StringComparer.Ordinal);
            _partnerlessByChild = families.Where(f => !Partners(f).Any())
                .SelectMany(f => Children(f).Select(c => (Child: c, Family: f.Xref!)))
                .ToLookup(x => x.Child, x => x.Family, StringComparer.Ordinal);
        }

        public List<string> WithPartners(IEnumerable<string> partners) => [.. _byPartners[Key(partners)]];

        public List<string> PartnerlessWithChild(IEnumerable<string> children) =>
            [.. children.SelectMany(c => _partnerlessByChild[c]).Distinct()];

        static string Key(IEnumerable<string> partners) => string.Join('\u001f', partners.Distinct().Order(StringComparer.Ordinal));
    }
}
