using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>
/// EventYear, the year of an event's last DATE, observed through GEN115 (age at death): the person is born in
/// 1800, so a recorded end year of 1925 is flagged and a missing year is not.
/// </summary>
public class EventYearTests
{
    private static IReadOnlyList<GedDiagnostic> AgeAtDeathFindings(params string[] personLines)
    {
        var lines = new List<string> { "0 HEAD", "1 GEDC", "2 VERS 7.0", "0 @I1@ INDI" };
        lines.AddRange(personLines);
        lines.Add("0 TRLR");
        var doc = Parse(string.Join("\n", lines));
        return PlausibilityChecker.Check(doc).Where(d => d.Code == "GEN115").ToList();
    }

    [Fact]
    public void MissingEvent_HasNoYear()
    {
        Assert.Empty(AgeAtDeathFindings("1 DEAT", "2 DATE 1925"));
    }

    [Fact]
    public void EventWithoutDate_HasNoYear()
    {
        Assert.Empty(AgeAtDeathFindings("1 BIRT", "2 DATE 1800", "1 DEAT", "2 PLAC Springfield"));
    }

    [Fact]
    public void UnparseableDate_HasNoYear()
    {
        Assert.Empty(AgeAtDeathFindings("1 BIRT", "2 DATE 1800", "1 DEAT", "2 DATE sometime last century"));
    }

    [Fact]
    public void MultipleDates_UseTheLastOne()
    {
        var flagged = AgeAtDeathFindings("1 BIRT", "2 DATE 1800", "1 DEAT", "2 DATE 1850", "2 DATE 1925");
        var notFlagged = AgeAtDeathFindings("1 BIRT", "2 DATE 1800", "1 DEAT", "2 DATE 1925", "2 DATE 1850");

        Assert.Contains("(1800-1925)", Assert.Single(flagged).Message);
        Assert.Empty(notFlagged);
    }

    [Theory]
    [InlineData("1925")]
    [InlineData("15 MAR 1925")]
    [InlineData("ABT 1925")]
    [InlineData("BEF 1925")]
    [InlineData("AFT 1925")]
    [InlineData("EST 1925")]
    [InlineData("BET 1925 AND 1930")]
    [InlineData("FROM 1925 TO 1930")]
    public void DateWithQualifier_YieldsTheFirstStatedYear(string date)
    {
        var findings = AgeAtDeathFindings("1 BIRT", "2 DATE 1800", "1 DEAT", $"2 DATE {date}");

        Assert.Contains("(1800-1925)", Assert.Single(findings).Message);
    }

    [Fact]
    public void PeriodWithNoStart_HasNoYear()
    {
        Assert.Empty(AgeAtDeathFindings("1 BIRT", "2 DATE 1800", "1 DEAT", "2 DATE TO 1925"));
    }
}
