using GedCore.Correlation;

namespace GedCore.Tests;

public class FindingDatesTests
{
    [Theory]
    [InlineData("1799", "1801", true)]
    [InlineData("12 MAR 1799", "13 MAR 1799", true)]
    [InlineData("MAR 1799", "APR 1799", true)]
    [InlineData("1799", "12 MAR 1799", false)]
    [InlineData("05 JUL 1844", "5 jul 1844", false)]
    [InlineData("ABT 1799", "1801", false)]
    [InlineData("ABT 1799", "1802", true)]
    [InlineData("BET 1790 AND 1800", "1820", false)]
    [InlineData("BEF 1799", "1850", false)]
    public void Conflict_JudgesPlainDates_ApproximateOnesByMoreThanTwoYears_AndNeverARangeOrBound(string a, string b, bool conflict) =>
        Assert.Equal(conflict, FindingDates.Conflict(a, b));

    [Theory]
    [InlineData("12 MAR 1799", "1799", true)]
    [InlineData("12 MAR 1799", "MAR 1799", true)]
    [InlineData("12 MAR 1799", "12 MAR 1799", true)]
    [InlineData("1799", "12 MAR 1799", false)]
    [InlineData("12 MAR 1799", "APR 1799", false)]
    [InlineData("BET 1790 AND 1800", "BET 1790 AND 1800", true)]
    public void Covers_WhenTheStatedDateIsTheHeldOneOrALessExactFormOfIt(string held, string stated, bool covers) =>
        Assert.Equal(covers, FindingDates.Covers(held, stated));

    [Fact]
    public void MoreSpecific_IsCoveringWithoutBeingTheSame()
    {
        Assert.True(FindingDates.MoreSpecific("12 MAR 1799", "1799"));
        Assert.False(FindingDates.MoreSpecific("1799", "1799"));
    }
}
