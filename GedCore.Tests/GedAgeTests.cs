namespace GedCore.Tests;

/// <summary><see cref="GedAge"/>: Parse, TryParse and ToString.</summary>
public class GedAgeTests
{
    [Theory]
    [InlineData("63y 4m 2d", 63, 4, 2)]
    [InlineData("63y", 63, 0, 0)]
    [InlineData("4m 2d", 0, 4, 2)]
    [InlineData("63y 2d", 63, 0, 2)]
    [InlineData("0d", 0, 0, 0)]
    [InlineData("0y 0m 0d", 0, 0, 0)]
    // Leading zeroes are accepted on input.
    [InlineData("007y 04m 02d", 7, 4, 2)]
    public void Parse_ValidGrammar_ProducesExpectedComponents(string text, int y, int m, int d)
    {
        var age = GedAge.Parse(text);
        Assert.Equal(new GedAge(y, m, d), age);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("4m 63y")]        // out of order
    [InlineData("63y 63y")]       // repeated unit
    [InlineData("63y  4m")]       // double space
    [InlineData(" 63y")]          // leading space
    [InlineData("63y ")]          // trailing space
    [InlineData("-1y")]           // sign
    [InlineData("1.5y")]          // decimal
    [InlineData("1w")]            // unknown unit
    [InlineData("y")]             // missing digits
    [InlineData("63")]            // missing unit
    public void Parse_InvalidGrammar_ThrowsFormatException(string text)
    {
        Assert.Throws<FormatException>(() => GedAge.Parse(text));
    }

    [Fact]
    public void Parse_MonthsOutOfRange_Throws()
    {
        var ex = Assert.Throws<FormatException>(() => GedAge.Parse("1y 12m"));
        Assert.Contains("months", ex.Message);
    }

    [Fact]
    public void Parse_DaysOutOfRange_Throws()
    {
        var ex = Assert.Throws<FormatException>(() => GedAge.Parse("1y 31d"));
        Assert.Contains("days", ex.Message);
    }

    [Fact]
    public void Parse_MonthsAtEleven_AndDaysAtThirty_AreValid()
    {
        var age = GedAge.Parse("1y 11m 30d");
        Assert.Equal(new GedAge(1, 11, 30), age);
    }

    [Fact]
    public void TryParse_InvalidInput_ReturnsFalseRatherThanThrowing()
    {
        Assert.False(GedAge.TryParse("bogus", out _));
        Assert.False(GedAge.TryParse(null, out _));
    }

    [Fact]
    public void TryParse_ValidInput_ReturnsTrueWithComponents()
    {
        Assert.True(GedAge.TryParse("2y 3m", out var age));
        Assert.Equal(new GedAge(2, 3, 0), age);
    }

    [Theory]
    [InlineData(63, 4, 2, "63y 4m 2d")]
    [InlineData(0, 0, 0, "0y 0m 0d")]
    // ToString always prints all three canonical components, no leading zeroes.
    [InlineData(7, 0, 9, "7y 0m 9d")]
    public void ToString_AlwaysPrintsAllThreeComponents(int y, int m, int d, string expected)
    {
        Assert.Equal(expected, new GedAge(y, m, d).ToString());
    }
}
