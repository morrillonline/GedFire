namespace GedCore.Tests;

/// <summary>GedMonths, driven through <see cref="GedDate"/> parsing and <see cref="GedDate.FormatExactGregorianDate"/>.</summary>
public class GedMonthsTests
{
    [Theory]
    [InlineData("JAN", 1)]
    [InlineData("FEB", 2)]
    [InlineData("MAR", 3)]
    [InlineData("APR", 4)]
    [InlineData("MAY", 5)]
    [InlineData("JUN", 6)]
    [InlineData("JUL", 7)]
    [InlineData("AUG", 8)]
    [InlineData("SEP", 9)]
    [InlineData("OCT", 10)]
    [InlineData("NOV", 11)]
    [InlineData("DEC", 12)]
    public void EveryMonthAbbreviation_ParsesToItsMonth(string abbreviation, int month) =>
        Assert.Equal(new DateTime(1800, month, 15), GedDate.Parse($"15 {abbreviation} 1800"));

    [Fact]
    public void MonthAbbreviation_IsCaseInsensitive() =>
        Assert.Equal(new DateTime(1800, 6, 15), GedDate.Parse("15 jun 1800"));

    [Fact]
    public void LongerMonthName_IsRecognizedByItsFirstThreeLetters() =>
        Assert.Equal(new DateTime(1800, 9, 15), GedDate.Parse("15 SEPTEMBER 1800"));

    [Fact]
    public void UnknownMonth_KeepsTheYearButYieldsNoDate()
    {
        var value = GedDate.ParseValue("15 XYZ 1800");
        Assert.NotNull(value);
        Assert.Equal(1800, value!.FromYear);
        Assert.Null(value.From);
    }

    [Theory]
    [InlineData(1, "5 JAN 1800")]
    [InlineData(2, "5 FEB 1800")]
    [InlineData(3, "5 MAR 1800")]
    [InlineData(4, "5 APR 1800")]
    [InlineData(5, "5 MAY 1800")]
    [InlineData(6, "5 JUN 1800")]
    [InlineData(7, "5 JUL 1800")]
    [InlineData(8, "5 AUG 1800")]
    [InlineData(9, "5 SEP 1800")]
    [InlineData(10, "5 OCT 1800")]
    [InlineData(11, "5 NOV 1800")]
    [InlineData(12, "5 DEC 1800")]
    public void FormatExactGregorianDate_PrintsTheGedcomMonthAbbreviation(int month, string expected) =>
        Assert.Equal(expected, GedDate.FormatExactGregorianDate(new DateTime(1800, month, 5)));
}
