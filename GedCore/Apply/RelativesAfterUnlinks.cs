namespace GedCore.Apply;

/// <summary>A tree as the delete ops observed so far leave its links.</summary>
internal sealed class RelativesAfterUnlinks(IExistingRelatives held) : IExistingRelatives
{
    readonly HashSet<(string Family, string Person)> _partners = [];
    readonly HashSet<(string Family, string Person)> _children = [];

    public void Observe(ChangeOp op)
    {
        switch (op)
        {
            case DeleteSpouseOp spouse:
                foreach (string family in FamiliesOf(spouse)) _partners.Add((family, spouse.Spouse));
                break;
            case DeleteChildOp child:
                _children.Add((child.Family, child.Child));
                break;
            case DeleteParentOp parent:
                UnlinkParent(parent);
                break;
        }
    }

    public Relative? Person(string xref) => held.Person(xref);

    public IReadOnlyList<string> FamiliesAsChild(string person) =>
        [.. held.FamiliesAsChild(person).Where(f => !_children.Contains((f, person)))];

    public IReadOnlyList<string> FamiliesAsPartner(string person) =>
        [.. held.FamiliesAsPartner(person).Where(f => !_partners.Contains((f, person)))];

    public Relative? Partner(string family, string tag) =>
        held.Partner(family, tag) is { } partner && !_partners.Contains((family, partner.Xref)) ? partner : null;

    public IReadOnlyList<Relative> Children(string family) =>
        [.. held.Children(family).Where(c => !_children.Contains((family, c.Xref)))];

    /// <summary>The people no longer in the place the op fills: the relatives a replacement replaces.</summary>
    public IEnumerable<string> Replaced(ChangeOp op) => op switch
    {
        CreateOrUpdateSpouseOp spouse => SpousesIn(held, spouse.Person).Except(SpousesIn(this, spouse.Person)),
        CreateOrUpdateChildOp child => Xrefs(held.Children(child.Family)).Except(Xrefs(Children(child.Family))),
        CreateOrUpdateParentOp parent => ParentsOf(held, parent).Except(ParentsOf(this, parent)),
        _ => [],
    };

    static IEnumerable<string> Xrefs(IEnumerable<Relative> relatives) => relatives.Select(r => r.Xref);

    static IEnumerable<string> SpousesIn(IExistingRelatives tree, string person) =>
        Xrefs(tree.FamiliesAsPartner(person)
            .SelectMany(f => new[] { tree.Partner(f, "HUSB"), tree.Partner(f, "WIFE") })
            .OfType<Relative>())
        .Where(x => x != person);

    // The child's families are read from the held tree: unlinking a parent leaves the child in the family.
    IEnumerable<string> ParentsOf(IExistingRelatives tree, CreateOrUpdateParentOp op) =>
        Xrefs(held.FamiliesAsChild(op.Person)
            .Select(f => tree.Partner(f, op.Role == "father" ? "HUSB" : "WIFE"))
            .OfType<Relative>());

    IEnumerable<string> FamiliesOf(DeleteSpouseOp op) =>
        op.Family is { } family ? [family] : FamiliesAsPartner(op.Person).Intersect(FamiliesAsPartner(op.Spouse));

    void UnlinkParent(DeleteParentOp op)
    {
        string tag = op.Role == "father" ? "HUSB" : "WIFE";
        foreach (string family in FamiliesAsChild(op.Person).Where(f => op.Family is null || f == op.Family))
            if (Partner(family, tag) is { } parent && (op.Parent is null || op.Parent == parent.Xref))
                _partners.Add((family, parent.Xref));
    }
}
