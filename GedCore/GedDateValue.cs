namespace GedCore;

/// <summary>Which DateValue grammar production a parsed <see cref="GedDateValue"/> matched.</summary>
public enum GedDateKind { Exact, About, Calculated, Estimated, Before, After, Between, Period }

/// <summary>
/// A parsed GEDCOM 7 DateValue. <see cref="From"/>/<see cref="To"/> are the
/// DateTime the primary/range-start and range-end resolve to, when they can
/// (null for a BCE date, a non-Gregorian-calendar date, or an unrecognized
/// month token). <see cref="FromYear"/>/<see cref="ToYear"/> are 0 when
/// unknown and otherwise survive even a partial date that leaves the
/// DateTime null — including a BCE year, which they hold negated.
/// </summary>
public sealed record GedDateValue(
    GedDateKind Kind,
    DateTime? From,
    DateTime? To,
    int FromYear,
    int ToYear);
