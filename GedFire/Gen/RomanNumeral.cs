using System.Text;

namespace GedFire.Gen;

/// <summary>The lowercase roman numerals the Register numbers a family's children with: i, ii, iii.</summary>
internal static class RomanNumeral
{
    static readonly (int Value, string Numeral)[] Numerals =
        [(1000, "m"), (900, "cm"), (500, "d"), (400, "cd"), (100, "c"), (90, "xc"), (50, "l"), (40, "xl"), (10, "x"), (9, "ix"), (5, "v"), (4, "iv"), (1, "i")];

    public static string Of(int number)
    {
        var roman = new StringBuilder();
        foreach (var (value, numeral) in Numerals)
            for (; number >= value; number -= value) roman.Append(numeral);
        return roman.ToString();
    }
}
