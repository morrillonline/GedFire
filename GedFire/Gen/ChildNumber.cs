namespace GedFire.Gen;

/// <summary>
/// A child's number in their family: "ii.", or "+ ii." for a child whose line is carried forward on a family page of
/// their own. The cards and the Register sketch write it the same way.
/// </summary>
internal static class ChildNumber
{
    public static string Of(int birthOrder, bool carriedForward) =>
        (carriedForward ? "+ " : "") + RomanNumeral.Of(birthOrder) + ".";
}
