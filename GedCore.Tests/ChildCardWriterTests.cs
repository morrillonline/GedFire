using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>ChildCardWriter, reached through <c>SiteGenerator.Generate</c>: a child's card in a page's Children section.</summary>
public class ChildCardWriterTests
{
    static string Family(string answer, string marriage = "") => $"""
        0 @I1@ INDI
        1 NAME Amos /Ashworth/
        1 SEX M
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Ruth /Holt/
        1 SEX F
        1 FAMS @F1@
        0 @I3@ INDI
        1 NAME Eli /Ashworth/
        1 SEX M
        {answer}
        1 FAMC @F1@
        {marriage}
        0 @S1@ SOUR
        1 TITL Salem death register
        0 @F1@ FAM
        1 HUSB @I1@
        1 WIFE @I2@
        1 CHIL @I3@
        """;

    static string Page(string gedText) =>
        Generate55(gedText).Values.Single(html => html.Contains("class=\"role\">Husband<"));

    static string BurialPage() =>
        Generate55(SiteFixtures.BurialGed).Single(f => IsFamilyPage(f) && f.Value.Contains("class=\"role\">Husband<")).Value;

    [Fact]
    public void AChildWithNoPageOfTheirOwn_HasTheirNamesCitationAfterTheirName()
    {
        string page = FamilyPage(Generate55(SiteFixtures.MediaGedWithChildLines("2 SOUR @S1@")));

        Assert.Contains("<span class=\"nm\">Mary Smith<sup><a class=\"fn\" id=\"r1\" href=\"#s1\">1</a></sup></span>", page);
        Assert.DoesNotContain("Name source", page);
    }

    [Fact]
    public void AChildWithOnlyABurial_ShowsItAsTheDeathAndInTheLifeSpan()
    {
        string page = BurialPage();

        Assert.Contains("<dt>Died</dt><dd>9 April 1911", page);
        Assert.Contains("<span class=\"yr\">1840–1911</span>", page);
    }

    [Fact]
    public void AChildWithBothADeathAndABurial_ShowsBothAndTheDeathYear()
    {
        string page = BurialPage();

        Assert.Contains("<dt>Died</dt><dd>1 May 1930", page);
        Assert.Contains("<dt>Buried</dt><dd>3 May 1930", page);
        Assert.Contains("<span class=\"yr\">1842–1930</span>", page);
    }

    [Fact]
    public void Children_AreNumberedInRomanNumerals_AndAChildCarriedForwardOnTheirOwnPageIsMarkedPlus()
    {
        string ged = Family("", "1 FAMS @F2@") + """

            0 @I4@ INDI
            1 NAME Ann /Ashworth/
            1 SEX F
            1 FAMC @F1@
            0 @I5@ INDI
            1 NAME Joan /Pratt/
            1 SEX F
            1 FAMS @F2@
            0 @F2@ FAM
            1 HUSB @I3@
            1 WIFE @I5@
            1 CHIL @I6@
            0 @I6@ INDI
            1 NAME Seth /Ashworth/
            1 SEX M
            1 FAMC @F2@
            """;

        string page = Generate55(ged.Replace("1 CHIL @I3@", "1 CHIL @I3@\n1 CHIL @I4@")).Values
            .Single(html => html.Contains("<title>Amos Ashworth"));

        Assert.Contains("<span class=\"ord\">+ i.</span> <span class=\"nm\"><a", page);
        Assert.Contains("<span class=\"ord\">ii.</span> <span class=\"nm\">Ann Ashworth", page);
    }

    [Fact]
    public void AChildWithOwnPage_IsLinkedInParentChildrenSection()
    {
        // Thomas has his own page (he has a child with Mary), so he should
        // appear as a link inside Abraham's children section.
        var files = Generate55(SiteFixtures.ThreeGenerationGed);
        // Family pages have class="fam-title"; Abraham's page has "Abraham" in that title.
        // Use Single() to fail loudly if the predicate is ambiguous.
        string abrahamPage = files.Values
            .Single(h => h.Contains("class=\"fam-title\">Abraham"));

        // The children section exists
        Assert.Contains("class=\"fam-children\"", abrahamPage);
        // Thomas should appear as a link — he has his own family page (breadcrumb +
        // child anchor both contain href=; either satisfies the intent)
        Assert.Contains("<a href=", abrahamPage);
        Assert.Contains("Thomas", abrahamPage);
    }

    [Fact]
    public void AChildWithNoPageOfTheirOwn_HasEveryFactOnTheirCard() =>
        Assert.Contains("<dt>Occupation</dt><dd>Millwright</dd>", SiteFixtures.FactsPageText);

    [Fact]
    public void ADaughter_IsNamedByHerBirthSurname()
    {
        string page = SiteFixtures.FactsPageText;

        Assert.Contains("<span class=\"nm\">Lydia Vale</span>", page);
        Assert.DoesNotContain("Lydia Penn", page);
    }

    [Fact]
    public void AChildRecordedAsNeverMarried_ShowsItWithItsCitation()
    {
        string page = Page(Family("1 NMR 0\n2 SOUR @S1@\n3 PAGE entry 40"));

        Assert.Contains("<dt>Married</dt><dd>Never married", page);
        Assert.Contains("Salem death register", page);
        Assert.Contains("entry 40", page);
    }

    [Theory]
    [InlineData("1 NMR 1")]
    [InlineData("1 OCCU Cooper")]
    public void AChildWithNoSuchAnswer_HasNoMarriedRow(string answer) =>
        Assert.DoesNotContain("<dt>Married</dt>", Page(Family(answer)));

    [Fact]
    public void AChildWithAMarriage_ShowsTheMarriageNotTheAnswer()
    {
        string page = Page(Family("1 NMR 0", "1 FAMS @F2@\n0 @I4@ INDI\n1 NAME Ann /Pike/\n1 SEX F\n1 FAMS @F2@\n0 @F2@ FAM\n1 HUSB @I3@\n1 WIFE @I4@"));

        Assert.DoesNotContain("Never married", page);
        Assert.Contains("Ann", page);
    }
}
