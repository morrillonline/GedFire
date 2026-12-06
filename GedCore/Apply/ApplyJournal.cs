namespace GedCore.Apply;

/// <summary>A citation a fact held before an op replaced its value and removed it.</summary>
internal sealed record RemovedCitation(string Source, string? Page, int? Quay);

/// <summary>
/// One fact an op wrote or created. The Written fields hold only the values this write set: null for a field it left
/// as it was. <see cref="NewPerson"/> is the placeholder of the new person the fact was created on, if any.
/// </summary>
internal sealed record JournaledFact(int Item, ChangeOp Op, string Record, string Tag, GedRecord Node, IReadOnlyList<Citation> Citations)
{
    public string? WrittenDate { get; init; }
    public string? WrittenPlace { get; init; }
    public string? WrittenValue { get; init; }
    public IReadOnlyList<RemovedCitation> Removed { get; init; } = [];

    /// <summary>The values the fact held before this write replaced them, as the log describes them.</summary>
    public string? Replaced { get; init; }

    public bool LessSpecific { get; init; }
    public string? NewPerson { get; init; }

    public bool SetsValue => WrittenDate is not null || WrittenPlace is not null || WrittenValue is not null;
}

/// <summary>A HUSB, WIFE or CHIL a relationship op put in a family that did not hold it.</summary>
internal sealed record JournaledLink(int Item, ChangeOp Op, string Family, string Tag, string Person, IReadOnlyList<Citation> Citations);

/// <summary>What each item of an in-memory apply wrote, for the evidence checks that read the changeset against it.</summary>
internal sealed class ApplyJournal
{
    public List<JournaledFact> Facts { get; } = [];
    public List<JournaledLink> Links { get; } = [];

    /// <summary>The items whose ops left the document as it was.</summary>
    public List<int> UnchangedItems { get; } = [];

    /// <summary>Placeholder → the real xref apply minted for it.</summary>
    public IReadOnlyDictionary<string, string> Minted { get; set; } = new Dictionary<string, string>();
}
