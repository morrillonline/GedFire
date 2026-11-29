namespace GedCore.Tests;

/// <summary>DateArithmetic, driven through <see cref="GedDate.AddAge"/>, SubtractAge and Diff.</summary>
public class DateArithmeticTests
{
    [Fact]
    public void AddAge_AppliesYearsMonthsDaysInThatOrder()
    {
        // Gravestone calculation: birth date plus inscribed age gives the
        // death date.
        var result = GedDate.AddAge(new DateTime(1777, 9, 27), new GedAge(63, 4, 2));
        Assert.Equal(new DateTime(1841, 1, 29), result);
    }

    [Fact]
    public void SubtractAge_IsTheInverseOperationForTheSameWorkedExample()
    {
        // Gravestone back-calculation: death date minus inscribed age.
        var result = GedDate.SubtractAge(new DateTime(1841, 1, 29), new GedAge(63, 4, 2));
        Assert.Equal(new DateTime(1777, 9, 27), result);
    }

    [Fact]
    public void AddAge_YearStep_ClampsFebruary29ToFebruary28()
    {
        var result = GedDate.AddAge(new DateTime(1840, 2, 29), new GedAge(1, 0, 0));
        Assert.Equal(new DateTime(1841, 2, 28), result);
    }

    [Fact]
    public void AddAge_MonthStep_ClampsToTargetMonthsLastValidDay()
    {
        // 31 MAR 1841 + one month = 30 APR 1841 -- not an invalid date, and
        // not a roll-forward into May.
        var result = GedDate.AddAge(new DateTime(1841, 3, 31), new GedAge(0, 1, 0));
        Assert.Equal(new DateTime(1841, 4, 30), result);
    }

    [Fact]
    public void AddAge_DayStep_RollsThroughMonthAndYearBoundaries()
    {
        var result = GedDate.AddAge(new DateTime(1841, 12, 30), new GedAge(0, 0, 5));
        Assert.Equal(new DateTime(1842, 1, 4), result);
    }

    [Fact]
    public void SubtractAge_AppliesNegatedYearMonthDayInTheSameOrder()
    {
        // 30 APR minus one month is 30 MAR (March has 31 days, so no
        // clamping is needed here -- the mirror case, AddAge_MonthStep_
        // ClampsToTargetMonthsLastValidDay above, is where clamping shows).
        var result = GedDate.SubtractAge(new DateTime(1841, 4, 30), new GedAge(0, 1, 0));
        Assert.Equal(new DateTime(1841, 3, 30), result);
    }

    [Fact]
    public void AddAge_ZeroAge_ReturnsSameDate()
    {
        var date = new DateTime(1900, 6, 15);
        Assert.Equal(date, GedDate.AddAge(date, default));
    }

    [Fact]
    public void AddAge_YearOutOfSupportedRange_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => GedDate.AddAge(new DateTime(9999, 1, 1), new GedAge(1, 0, 0)));
    }

    [Fact]
    public void Diff_WorkedExample_MatchesTheAgeUsedToBuildIt()
    {
        // The same 63y 4m 2d age the AddAge/SubtractAge worked examples use,
        // recovered from the two dates that bracket it.
        var age = GedDate.Diff(new DateTime(1777, 9, 27), new DateTime(1841, 1, 29));
        Assert.Equal(new GedAge(63, 4, 2), age);
    }

    [Fact]
    public void Diff_EqualDates_ReturnsAllZeroes()
    {
        var date = new DateTime(1900, 1, 1);
        Assert.Equal(new GedAge(0, 0, 0), GedDate.Diff(date, date));
    }

    [Fact]
    public void Diff_FromAfterTo_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(
            () => GedDate.Diff(new DateTime(1900, 1, 2), new DateTime(1900, 1, 1)));
    }

    [Theory]
    [InlineData("1777-09-27", "1841-01-29")]
    [InlineData("1840-02-29", "1841-02-28")]  // leap-day edge
    [InlineData("1900-01-01", "1900-01-01")]  // equal dates
    [InlineData("2000-01-31", "2000-03-01")]  // crosses a short February
    [InlineData("1999-12-31", "2000-01-01")]  // crosses a year boundary by one day
    public void Diff_RoundTripsThroughAddAge_ForAnyOrderedPair(string fromStr, string toStr)
    {
        var from = DateTime.Parse(fromStr, System.Globalization.CultureInfo.InvariantCulture);
        var to = DateTime.Parse(toStr, System.Globalization.CultureInfo.InvariantCulture);

        var age = GedDate.Diff(from, to);
        Assert.Equal(to, GedDate.AddAge(from, age));

        // Every component Diff produces is within the ranges GedAge.Parse
        // itself accepts (months 0-11, days 0-30), so the printed value can
        // always be pasted straight into a later --op add call.
        Assert.InRange(age.Months, 0, 11);
        Assert.InRange(age.Days, 0, 30);
        Assert.True(age.Years >= 0);
    }

    [Fact]
    public void Diff_OutputStringIsValidGedAgeInput()
    {
        var age = GedDate.Diff(new DateTime(1777, 9, 27), new DateTime(1841, 1, 29));
        string printed = age.ToString();
        Assert.Equal("63y 4m 2d", printed);
        Assert.Equal(age, GedAge.Parse(printed));
    }
}
