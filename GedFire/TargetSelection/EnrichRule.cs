using GedCore.Points;
using GedFire.Gen;

namespace GedFire.TargetSelection;

/// <summary>One birth, death or marriage the Enrich person card lists, on the record that holds it.</summary>
public sealed record ListedFact(string Tag, string Record, EnrichmentEntry Entry)
{
    /// <summary>One gap per missing part: each is a point of the card.</summary>
    public IEnumerable<EnrichGap> Gaps
    {
        get
        {
            if (Entry.MissingDate) yield return new EnrichGap(Tag, Record, "date");
            if (Entry.MissingPlace) yield return new EnrichGap(Tag, Record, "place");
            if (Entry.MissingCitation) yield return new EnrichGap(Tag, Record, "citation");
            if (Entry.BelowQuay is not null) yield return new EnrichGap(Tag, Record, EnrichRule.QuayPart);
        }
    }
}

/// <summary>
/// The Enrich person rule, the one place it is written: the deal prices a card by it and the points preview pays by
/// it. A birth, a death and each marriage is listed while its date or place is not exact or it has no citation; each
/// missing part is a point. An honest cited range is not a missing date, and an exact burial stands for the death.
/// A cited fact whose best QUAY a changeset raises pays the card again, whether or not it was listed; a fact is listed
/// for its grade alone only when the caller asks, by a QUAY its best citation falls below.
/// </summary>
public static class EnrichRule
{
    /// <summary>The part of a gap a raise of the fact's best QUAY closes.</summary>
    public const string QuayPart = "quay";

    /// <summary>
    /// The facts the card lists for <paramref name="person"/>, the marriage of each spouse family <paramref name="listsMarriageOf"/>
    /// accepts among them. With <paramref name="belowQuay"/>, a cited fact whose best QUAY is below it is listed too.
    /// </summary>
    public static List<ListedFact> ListedFacts(
        GedIndividual person, HonestRange honestRange, Func<GedFamily, bool>? listsMarriageOf = null, int? belowQuay = null)
    {
        var listing = new Listing(honestRange, belowQuay);
        listing.AddIfImprovable("Birth", "BIRT", person.Xref, person.Birth);
        if (BurialSatisfiesDeath(person))
            listing.AddIfBelowQuay("Burial", "DEAT", person.Xref, person.Burial!);
        else
            listing.AddIfImprovable("Death", "DEAT", person.Xref, person.Death);
        // A family with no MARR at all is listed too: its date, place and citation are all missing.
        foreach (var family in person.FamSpouse.Where(f => listsMarriageOf?.Invoke(f) ?? true))
            listing.AddIfImprovable("Marriage", "MARR", family.Xref, family.Marriage);
        return listing.Facts;
    }

    /// <summary>Every gap the card lists for <paramref name="person"/>, across all of the person's marriages.</summary>
    public static IEnumerable<EnrichGap> Gaps(GedIndividual person, HonestRange honestRange) =>
        ListedFacts(person, honestRange).SelectMany(f => f.Gaps);

    /// <summary>The QUAY a raise is paid toward; a cited fact below it pays the card again when its best grade rises.</summary>
    public const int TopQuay = 3;

    /// <summary>
    /// Each birth, death (an exact burial standing for it) and marriage of the person that was cited below
    /// <see cref="TopQuay"/> in <paramref name="was"/> and has a higher best grade in <paramref name="now"/>. Each pays the
    /// card again, as one more gap closed. A citation without QUAY grades below every QUAY.
    /// </summary>
    public static IEnumerable<EnrichGap> RaisedQuays(GedIndividual was, GedIndividual now)
    {
        if (Raised(was.Birth, now.Birth)) yield return QuayGap("BIRT", now.Xref);
        if (Raised(DeathFact(was), DeathFact(now))) yield return QuayGap("DEAT", now.Xref);
        var marriages = was.FamSpouse.ToDictionary(f => f.Xref, f => f.Marriage, StringComparer.Ordinal);
        foreach (var family in now.FamSpouse)
            if (marriages.TryGetValue(family.Xref, out var before) && Raised(before, family.Marriage))
                yield return QuayGap("MARR", family.Xref);
    }

    static EnrichGap QuayGap(string tag, string record) => new(tag, record, QuayPart);

    static bool Raised(GedEvent? was, GedEvent? now) =>
        IsCited(was) && BestQuay(was!) < TopQuay && now is not null && BestQuay(now) > BestQuay(was!);

    const int Ungraded = -1;

    static int BestQuay(GedEvent gedEvent) =>
        gedEvent.Sources.Where(s => !s.NoCitation).Select(s => s.Quay ?? Ungraded).DefaultIfEmpty(Ungraded).Max();

    static GedEvent? DeathFact(GedIndividual person) => BurialSatisfiesDeath(person) ? person.Burial : person.Death;

    /// <summary>A personal-note pseudo-source and a citation of no source record no evidence, so neither cites the fact.</summary>
    public static bool IsCited(GedEvent? gedEvent) => gedEvent is not null && gedEvent.Sources.Any(s => !s.NoCitation);

    // An exact burial closes the death gap: it dates the death closely enough for the study's purposes.
    static bool BurialSatisfiesDeath(GedIndividual person) =>
        person.Burial is { } burial && ExactnessRules.IsExactDate(burial.Date) && ExactnessRules.IsExactPlace(burial.Place);

    sealed class Listing(HonestRange honestRange, int? belowQuay)
    {
        public List<ListedFact> Facts { get; } = [];

        public void AddIfImprovable(string fact, string tag, string record, GedEvent? gedEvent)
        {
            bool missingDate = !ExactnessRules.IsExactDate(gedEvent?.Date) && !(gedEvent is not null && honestRange.Closes(gedEvent));
            bool missingPlace = !ExactnessRules.IsExactPlace(gedEvent?.Place);
            bool missingCitation = !IsCited(gedEvent);
            if (missingDate || missingPlace || missingCitation || IsBelowQuay(gedEvent))
                Add(fact, tag, record, gedEvent, missingDate, missingPlace, missingCitation);
        }

        // An exact burial standing for the death closes the death's date, place and citation gaps; only its grade can be listed.
        public void AddIfBelowQuay(string fact, string tag, string record, GedEvent gedEvent)
        {
            if (IsBelowQuay(gedEvent)) Add(fact, tag, record, gedEvent, false, false, false);
        }

        bool IsBelowQuay(GedEvent? gedEvent) => belowQuay is int quay && IsCited(gedEvent) && BestQuay(gedEvent!) < quay;

        void Add(string fact, string tag, string record, GedEvent? gedEvent, bool missingDate, bool missingPlace, bool missingCitation)
        {
            bool below = IsBelowQuay(gedEvent);
            int bestQuay = below ? BestQuay(gedEvent!) : Ungraded;
            Facts.Add(new ListedFact(tag, record, new EnrichmentEntry
            {
                Fact = fact,
                CurrentDate = string.IsNullOrEmpty(gedEvent?.Date) ? null : gedEvent.Date,
                CurrentPlace = string.IsNullOrEmpty(gedEvent?.Place) ? null : gedEvent.Place,
                MissingDate = missingDate,
                MissingPlace = missingPlace,
                MissingCitation = missingCitation,
                BelowQuay = below ? belowQuay : null,
                CurrentQuay = bestQuay == Ungraded ? null : bestQuay,
            }));
        }
    }
}
