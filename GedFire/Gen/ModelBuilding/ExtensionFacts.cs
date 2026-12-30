using GedCore;

namespace GedFire.Gen.ModelBuilding;

internal static class ExtensionFacts
{
    // An extension with a date, place or citation reads as a fact; others are a program's own bookkeeping.
    public static bool IsFact(GedRecord rec) =>
        rec.Tag.StartsWith('_') && rec.Children.Any(c => c.Tag is "DATE" or "PLAC" or "SOUR");
}
