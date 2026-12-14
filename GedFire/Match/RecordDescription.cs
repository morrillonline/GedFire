namespace GedFire.Match;

// ---------------------------------------------------------------------------
// The structured description of one historical record — a census household,
// an obituary's survivors, a probate file's heirs — that match_record scores
// against the tree. Pure input data; RecordMatcher does the matching.
// ---------------------------------------------------------------------------

public sealed record RecordDescription
{
    public required IReadOnlyList<RecordPersonDescription> Persons { get; init; }
    public IReadOnlyList<RecordRelationship> Relationships { get; init; } = [];
    public RecordEventDescription? Event { get; init; }

    /// <summary>Index of the one person to identify; null identifies them all.</summary>
    public int? Focus { get; init; }
}

public sealed record RecordPersonDescription
{
    public required string Name { get; init; }

    /// <summary>The record's own label — "head", "wife", "survivor", "deceased". Free text, echoed back.</summary>
    public string? Role { get; init; }

    public bool? IsMale { get; init; }
    public int? BirthYear { get; init; }

    /// <summary>The age the record states, from which <see cref="BirthYear"/> was computed; null when it stated a birth year or neither.</summary>
    public int? Age { get; init; }

    public string? BirthPlace { get; init; }

    /// <summary>The death year the record states.</summary>
    public int? DeathYear { get; init; }

    /// <summary>True when the record shows this person dead at the event's date.</summary>
    public bool? Deceased { get; init; }

    /// <summary>The youngest this person can be at the event, as the caller reads the record.</summary>
    public int? MinAge { get; init; }

    /// <summary>The record shows this person dead: it says so, or it states a death year.</summary>
    public bool IsDeceased => Deceased == true || DeathYear is not null;

    /// <summary>The tree person the record already binds this person to; matching then confirms rather than searches.</summary>
    public string? Xref { get; init; }

    /// <summary>The finding's new person (a @New...@ placeholder) who stands for this record person; never scored.</summary>
    public string? Placeholder { get; init; }
}

public enum RecordRelationshipKind { SpouseOf, ChildOf, ParentOf, SiblingOf }

/// <summary>
/// A relationship the record itself states, by index into
/// <see cref="RecordDescription.Persons"/>: for ChildOf, From is the child of
/// To; for ParentOf, From is a parent of To; SpouseOf and SiblingOf are
/// symmetric.
/// </summary>
public sealed record RecordRelationship(RecordRelationshipKind Kind, int From, int To);

public sealed record RecordEventDescription
{
    public int? Year { get; init; }

    /// <summary>The GEDCOM date as the record gives it, from which <see cref="Year"/> is read.</summary>
    public string? Date { get; init; }

    public string? Place { get; init; }

    /// <summary>Free text ("census", "obituary"). Context only; never scored.</summary>
    public string? Type { get; init; }
}

/// <summary>The kin the record states for one person, resolved from relationship indexes to the persons themselves.</summary>
public sealed record StatedKin(
    IReadOnlyList<RecordPersonDescription> Spouses,
    IReadOnlyList<RecordPersonDescription> Parents,
    IReadOnlyList<RecordPersonDescription> Children,
    IReadOnlyList<RecordPersonDescription> Siblings)
{
    public bool Any => Spouses.Count + Parents.Count + Children.Count + Siblings.Count > 0;

    // By reference: two record persons can be equal in every field.
    IReadOnlyDictionary<RecordPersonDescription, int> _indexes = new Dictionary<RecordPersonDescription, int>(ReferenceEqualityComparer.Instance);

    /// <summary>The index in <see cref="RecordDescription.Persons"/> of a stated kin; null for kin not resolved from a record.</summary>
    public int? IndexOf(RecordPersonDescription kin) => _indexes.TryGetValue(kin, out int index) ? index : null;

    public static StatedKin Resolve(RecordDescription record, int index)
    {
        List<RecordPersonDescription> spouses = [], parents = [], children = [], siblings = [];
        var indexes = new Dictionary<RecordPersonDescription, int>(ReferenceEqualityComparer.Instance);
        foreach (var rel in record.Relationships)
        {
            if (rel.From != index && rel.To != index) continue;
            int otherIndex = rel.From == index ? rel.To : rel.From;
            var other = record.Persons[otherIndex];
            indexes[other] = otherIndex;
            switch (rel.Kind)
            {
                case RecordRelationshipKind.SpouseOf: spouses.Add(other); break;
                case RecordRelationshipKind.SiblingOf: siblings.Add(other); break;
                case RecordRelationshipKind.ChildOf: (rel.From == index ? parents : children).Add(other); break;
                case RecordRelationshipKind.ParentOf: (rel.From == index ? children : parents).Add(other); break;
            }
        }
        return new StatedKin(spouses, parents, children, siblings) { _indexes = indexes };
    }
}
