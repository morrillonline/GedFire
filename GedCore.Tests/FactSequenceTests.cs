using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>FactSequence, reached through <c>SiteGenerator.Generate</c>: which facts a card shows and in what order.</summary>
public class FactSequenceTests
{
    // Ned heads a family with one child, so his card is the page's first.
    static string NedPage(string nedFacts) => FamilyPage(Generate55($"""
        0 @I1@ INDI
        1 NAME Ned /Hill/
        1 SEX M
        {nedFacts}
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Tom /Hill/
        1 SEX M
        1 FAMC @F1@
        0 @F1@ FAM
        1 HUSB @I1@
        1 CHIL @I2@
        """));

    static void AssertInOrder(string page, params string[] rows)
    {
        int[] positions = [.. rows.Select(r => page.IndexOf(r, StringComparison.Ordinal))];

        Assert.True(positions.All(p => p >= 0), "a row is missing");
        Assert.Equal(positions.Order(), positions);
    }

    [Fact]
    public void ALifesFacts_AreInDateOrder_BetweenTheBirthAndTheDeath()
    {
        string text = SiteFixtures.FactsPageText;
        int[] rows = [.. new[] { "<dt>Born</dt><dd>1801", "<dt>Resided</dt>", "<dt>Occupation</dt><dd>Miller",
                                 "<dt>Census</dt>", "<dt>Died</dt><dd>1870" }.Select(r => text.IndexOf(r))];

        Assert.True(rows.All(r => r >= 0), "a row is missing");
        Assert.Equal(rows.Order(), rows);
    }

    [Fact]
    public void TheCouplesFacts_AreRowsOnTheHusbandsCard_InDateOrder()
    {
        string text = SiteFixtures.FactsPageText;
        int engaged = text.IndexOf("<dt>Engaged</dt><dd>1827</dd>");
        int married = text.IndexOf("<dt>Married</dt><dd>1828");

        Assert.True(engaged >= 0 && married > engaged, "the engagement does not precede the marriage");
    }

    [Fact]
    public void AnUndatedFact_FollowsTheDatedOnes_EvenWhenWrittenFirst()
    {
        string page = NedPage("1 OCCU Cooper\n1 EDUC Grammar school\n2 DATE 1850");

        AssertInOrder(page, "<dt>Education</dt>", "<dt>Occupation</dt>");
    }

    [Fact]
    public void ACremation_FollowsTheDeathAndBurialRows_WhileOtherFactsPrecedeThem()
    {
        string page = NedPage("""
            1 DEAT
            2 DATE 1870
            1 BURI
            2 DATE 1871
            1 CREM
            2 DATE 1872
            1 EDUC Grammar school
            2 DATE 1880
            """);

        AssertInOrder(page, "<dt>Education</dt>", "<dt>Died</dt>", "<dt>Buried</dt>", "<dt>Cremated</dt>");
    }
}
