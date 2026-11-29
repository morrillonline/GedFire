namespace GedCore.Tests;

/// <summary>DualYear, driven through <see cref="GedDate.ResolveDualYear"/>.</summary>
public class DualYearTests
{
    [Theory]
    [InlineData("1691/2", 1692)]   // representative dual-year date
    [InlineData("1745/46", 1746)]
    [InlineData("5/6", 6)]         // single-digit years on both sides
    [InlineData("1800", 1800)]     // no slash: passes through unchanged
    public void ResolveDualYear_ResolvesRightHandYear(string input, int expected)
    {
        Assert.Equal(expected, GedDate.ResolveDualYear(input));
    }

    [Theory]
    [InlineData("5/678")]   // right-hand suffix longer than the left year
    [InlineData("/6")]      // missing left year
    [InlineData("5/")]      // missing right-hand suffix
    [InlineData("17a5/46")] // non-digit characters
    public void ResolveDualYear_MalformedInput_Throws(string input)
    {
        Assert.Throws<FormatException>(() => GedDate.ResolveDualYear(input));
    }
}
