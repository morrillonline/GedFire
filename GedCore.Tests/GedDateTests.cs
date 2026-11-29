namespace GedCore.Tests;

/// <summary>The <see cref="GedDate"/> facade's own conveniences: ParseYear, Parse and FormatExactGregorianDate.</summary>
public class GedDateTests
{
    [Theory]
    [InlineData(null,       0)]
    [InlineData("",         0)]
    [InlineData("1800",     1800)]
    [InlineData("ABT 1800", 1800)]
    [InlineData("15 JUN 1800", 1800)]
    [InlineData("1745/46",  1745)]   // double date: ParseYear takes the left (old-style) year
    public void ParseYear(string? input, int expected)
        => Assert.Equal(expected, GedDate.ParseYear(input));

    [Fact] public void Parse_Null_ReturnsNull()  => Assert.Null(GedDate.Parse(null));
    [Fact] public void Parse_Empty_ReturnsNull() => Assert.Null(GedDate.Parse(""));

    [Fact]
    public void Parse_YearOnly_ReturnsJan1()
    {
        var d = GedDate.Parse("1800");
        Assert.NotNull(d);
        Assert.Equal(new DateTime(1800, 1, 1), d!.Value);
    }

    [Fact]
    public void Parse_FullDate()
    {
        var d = GedDate.Parse("15 JUN 1800");
        Assert.NotNull(d);
        Assert.Equal(new DateTime(1800, 6, 15), d!.Value);
    }

    [Fact]
    public void Parse_MonthYear_Day1()
    {
        var d = GedDate.Parse("JUN 1800");
        Assert.NotNull(d);
        Assert.Equal(new DateTime(1800, 6, 1), d!.Value);
    }

    [Fact]
    public void Parse_Approximate_SkipsAbtToken()
    {
        // "ABT" starts with "AB", so the token is skipped; the year still parses.
        var d = GedDate.Parse("ABT 1800");
        Assert.NotNull(d);
        Assert.Equal(1800, d!.Value.Year);
    }

    [Fact]
    public void Parse_Private_ReturnsNull() => Assert.Null(GedDate.Parse("PRIVATE 1800"));

    [Fact]
    public void Parse_DoubleDate_NormalisesToGregorianYear()
    {
        // "1745/46" means Julian 1745 = Gregorian 1746. Parse computes 1746.
        // This intentionally differs from ParseYear, which returns the left side (1745).
        var d = GedDate.Parse("1745/46");
        Assert.NotNull(d);
        Assert.Equal(1746, d!.Value.Year);
    }

    [Theory]
    [InlineData(null,          0,    null)]
    [InlineData("",            0,    null)]
    [InlineData("1800",        1800, "1800-01-01")]
    [InlineData("ABT 1800",    1800, "1800-01-01")]
    [InlineData("15 JUN 1800", 1800, "1800-06-15")]
    [InlineData("1745/46",     1745, "1746-01-01")]
    [InlineData("JUN 1800",    1800, "1800-06-01")]
    [InlineData("ABT. 1780",   1780, "1780-01-01")]
    [InlineData("5/6",         0,    null)]
    [InlineData("PRIVATE 1800", 0,   null)]
    public void ParseAndParseYear_ReturnTheFromYearAndFromDateOfParseValue(
        string? date, int expectedYear, string? expectedParse)
    {
        Assert.Equal(expectedYear, GedDate.ParseYear(date));
        DateTime? expected = expectedParse is null ? null : DateTime.Parse(expectedParse);
        Assert.Equal(expected, GedDate.Parse(date));
    }

    [Fact]
    public void FormatExactGregorianDate_RoundTripsThroughParseExactGregorianDate()
    {
        var date = new DateTime(1777, 9, 27);
        string formatted = GedDate.FormatExactGregorianDate(date);
        Assert.Equal("27 SEP 1777", formatted);
        Assert.Equal(date, GedDate.ParseExactGregorianDate(formatted));
    }
}
