using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>EventProse, reached through <c>SiteGenerator.Generate</c>: the dates and places of a fact told in running prose.</summary>
public class EventProseTests
{
    // Ned's second marriage, to Joan, is childless, so it is told in prose on his card.
    static string PageWithSecondMarriage(string marriageLines) => FamilyPage(Generate55($"""
        0 @I1@ INDI
        1 NAME Ned /Hill/
        1 SEX M
        1 FAMS @F1@
        1 FAMS @F2@
        0 @I2@ INDI
        1 NAME Sue /Hill/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Tom /Hill/
        1 SEX M
        1 FAMC @F1@
        0 @I4@ INDI
        1 NAME Joan /Reed/
        1 SEX F
        1 FAMS @F2@
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        0 @F2@ FAM
        1 HUSB @I1@
        1 WIFE @I4@
        1 MARR
        {marriageLines}
        """));

    [Theory]
    [InlineData("2 DATE ABT 12 MAR 1840\n2 PLAC Salem, Massachusetts", "m. in Salem, Mass., ca. 12 March 1840")]
    [InlineData("2 DATE ABT. 1840", "m. ca. 1840")]
    [InlineData("2 DATE 1 SEP 1840\n2 PLAC Albany, New York", "m. in Albany, N.Y., 1 Sept. 1840")]
    [InlineData("2 PLAC Dover, New Hampshire", "m. in Dover, N.H.")]
    [InlineData("2 DATE 1 SEP 1840\n2 PLAC at sea", "m. at sea, 1 Sept. 1840")]
    public void AnEventInAList_AbbreviatesALongMonth_ReadsApproximatelyAsCa_AndAbbreviatesItsState(string marriageLines, string expected) =>
        Assert.Contains(expected, PageWithSecondMarriage(marriageLines));
}
