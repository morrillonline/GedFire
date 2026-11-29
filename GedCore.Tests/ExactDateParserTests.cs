namespace GedCore.Tests;

/// <summary>
/// ExactDateParser, driven through <see cref="GedDate.ExactFullDateIdentity"/>,
/// <see cref="GedDate.NormalizeDualDate"/> and <see cref="GedDate.ParseExactGregorianDate"/>.
/// </summary>
public class ExactDateParserTests
{
    [Fact]
    public void ExactDate_ResolvesCalendarDayMonthYear()
    {
        var id = GedDate.ExactFullDateIdentity("2 JUN 1949");
        Assert.Equal(new GedDate.ExactDateIdentity("GREGORIAN", 2, 6, 1949), id);
    }

    [Fact]
    public void DayPadding_IsInsignificant()
    {
        Assert.Equal(GedDate.ExactFullDateIdentity("2 JUN 1949"), GedDate.ExactFullDateIdentity("02 JUN 1949"));
    }

    [Fact]
    public void OmittedCalendar_MeansGregorian()
    {
        Assert.Equal(GedDate.ExactFullDateIdentity("2 JUN 1949"), GedDate.ExactFullDateIdentity("GREGORIAN 2 JUN 1949"));
    }

    [Fact]
    public void ExplicitNonGregorianCalendar_IsPartOfTheIdentity_NoConversionInvented()
    {
        var julian = GedDate.ExactFullDateIdentity("JULIAN 2 JUN 1949");
        Assert.Equal(new GedDate.ExactDateIdentity("JULIAN", 2, 6, 1949), julian);
        Assert.NotEqual(GedDate.ExactFullDateIdentity("2 JUN 1949"), julian);
    }

    [Fact]
    public void DualYear_UsesResolvedRightHandYear()
    {
        Assert.Equal(GedDate.ExactFullDateIdentity("11 FEB 1692"), GedDate.ExactFullDateIdentity("11 FEB 1691/2"));
    }

    [Theory]
    [InlineData("1949")]                    // year-only: partial
    [InlineData("JUN 1949")]                // month-year: partial
    [InlineData("ABT 2 JUN 1949")]          // qualified
    [InlineData("BEF 2 JUN 1949")]          // qualified
    [InlineData("BET 1 JUN 1949 AND 3 JUN 1949")]  // range
    [InlineData("FROM 2 JUN 1949")]         // period
    [InlineData("2 JUN 1949 BCE")]          // BCE epoch
    [InlineData("")]
    [InlineData(null)]
    public void AnythingLessThanAnExactFullDate_ReturnsNull(string? date) =>
        Assert.Null(GedDate.ExactFullDateIdentity(date));

    [Fact]
    public void DifferentDates_AreNotEqual()
    {
        Assert.NotEqual(GedDate.ExactFullDateIdentity("2 JUN 1949"), GedDate.ExactFullDateIdentity("3 JUN 1949"));
    }

    [Fact]
    public void NormalizeDualDate_WorkedExample_ResolvesTheRightHandYear()
    {
        Assert.Equal("11 FEB 1692", GedDate.NormalizeDualDate("11 FEB 1691/2"));
    }

    [Fact]
    public void NormalizeDualDate_PlainYear_PassesThroughUnchanged()
    {
        Assert.Equal("11 FEB 1780", GedDate.NormalizeDualDate("11 FEB 1780"));
    }

    [Theory]
    [InlineData("1691/2")]                // missing day/month
    [InlineData("11 FEB")]                 // missing year
    [InlineData("ABT 11 FEB 1691/2")]      // qualifier not accepted
    [InlineData("35 FEB 1691/2")]          // day out of range
    [InlineData("11 XYZ 1691/2")]          // unrecognized month
    [InlineData("")]
    public void NormalizeDualDate_OutsideTheExactGrammar_Throws(string input)
    {
        Assert.Throws<FormatException>(() => GedDate.NormalizeDualDate(input));
    }

    [Fact]
    public void ParseExactGregorianDate_ValidDate_ParsesToExpectedDateTime()
    {
        Assert.Equal(new DateTime(1777, 9, 27), GedDate.ParseExactGregorianDate("27 SEP 1777"));
    }

    [Theory]
    [InlineData("ABT 1780")]           // qualifier
    [InlineData("BEF 1854")]           // qualifier
    [InlineData("1780")]               // year-only, partial
    [InlineData("JUN 1780")]           // month-year only, partial
    [InlineData("15 JUN 1691/2")]      // dual-dated year not accepted here
    [InlineData("30 FEB 1900")]        // no such calendar date
    [InlineData("15 JUN 4000 BCE")]    // BCE epoch
    [InlineData("GREGORIAN 15 JUN 1800")] // calendar prefix
    [InlineData("")]
    public void ParseExactGregorianDate_OutsideTheExactGrammar_Throws(string input)
    {
        Assert.Throws<FormatException>(() => GedDate.ParseExactGregorianDate(input));
    }
}
