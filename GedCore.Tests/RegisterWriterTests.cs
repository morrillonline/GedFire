using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>RegisterWriter, reached through <c>SiteGenerator.Generate</c>: a family page's Register sketch for print.</summary>
public class RegisterWriterTests
{
    // Three generations of Ash: John, his son Jonathan, and Jonathan's son Nathaniel, whose family the sketch tells.
    internal const string Ged = """
        0 @S1@ SOUR
        1 TITL Salisbury Town Records
        0 @I1@ INDI
        1 NAME John /Ash/
        1 SEX M
        1 FAMS @F1@
        0 @I2@ INDI
        1 NAME Jonathan /Ash/
        1 SEX M
        1 FAMC @F1@
        1 FAMS @F2@
        0 @I3@ INDI
        1 NAME Ann /Hale/
        1 SEX F
        1 FAMS @F2@
        0 @I4@ INDI
        1 NAME Nathaniel /Ash/
        1 SEX M
        1 BIRT
        2 DATE 14 FEB 1789
        2 PLAC Salisbury, New Hampshire
        2 SOUR @S1@
        3 PAGE 114
        1 DEAT
        2 DATE 3 NOV 1861
        2 PLAC Salisbury, New Hampshire
        1 OCCU Millwright
        1 FAMC @F2@
        1 FAMS @F3@
        0 @I5@ INDI
        1 NAME Mercy /Whitfield/
        1 SEX F
        1 BIRT
        2 DATE 2 JUN 1794
        2 PLAC Andover, New Hampshire
        1 FAMC @F4@
        1 FAMS @F3@
        0 @I6@ INDI
        1 NAME Aaron /Whitfield/
        1 SEX M
        1 FAMS @F4@
        0 @I7@ INDI
        1 NAME Levi /Ash/
        1 SEX M
        1 BIRT
        2 DATE 21 MAR 1818
        2 PLAC Salisbury, New Hampshire
        1 DEAT
        2 DATE 2 AUG 1842
        2 PLAC at sea
        1 FAMC @F3@
        0 @I8@ INDI
        1 NAME Susan /Ash/
        1 SEX F
        1 BIRT
        2 DATE 11 SEP 1821
        1 FAMC @F3@
        0 @F1@ FAM
        1 HUSB @I1@
        1 CHIL @I2@
        0 @F2@ FAM
        1 HUSB @I2@
        1 WIFE @I3@
        1 CHIL @I4@
        0 @F3@ FAM
        1 HUSB @I4@
        1 WIFE @I5@
        1 MARR
        2 DATE 28 NOV 1815
        2 PLAC Andover, New Hampshire
        2 SOUR @S1@
        3 PAGE 77
        1 CHIL @I7@
        1 CHIL @I8@
        0 @F4@ FAM
        1 HUSB @I6@
        1 CHIL @I5@
        """;

    /// <summary>The Register sketch of the page whose title starts with <paramref name="title"/>.</summary>
    internal static string Sketch(Dictionary<string, string> files, string title)
    {
        string page = files.Values.Single(html => html.Contains("<title>" + title));
        return page[page.IndexOf("<section class=\"register\">", StringComparison.Ordinal)..];
    }

    static string Nathaniel() => Sketch(Generate55(Ged), "Nathaniel Ash");

    [Fact]
    public void TheSubject_IsNamedWithTheirGeneration_AndTheirBirthAndDeathAreOneSentence()
    {
        string sketch = Nathaniel();

        Assert.Contains("<span class=\"rg-name\">Nathaniel<sup class=\"gen\">3</sup> Ash</span>", sketch);
        Assert.Contains(" was born in Salisbury, New Hampshire, 14 February 1789<sup><a class=\"fn\" id=\"dr1\" href=\"#ds1\">1</a></sup>" +
                        " and died there 3 November 1861.", sketch);
    }

    [Fact]
    public void TheMarriage_NamesTheSpouseAndHerParents_AndItsNoteFollowsTheComma() =>
        Assert.Contains(" He married in Andover, New Hampshire, 28 November 1815,<sup><a class=\"fn\" id=\"dr2\" href=\"#ds2\">2</a></sup>" +
                        " <span class=\"rg-name\">Mercy Whitfield</span>, who was born in Andover, New Hampshire, 2 June 1794," +
                        " daughter of Aaron Whitfield.", Nathaniel());

    static string WithFacts(string facts) =>
        Sketch(Generate55(Ged.ReplaceLineEndings("\n").Replace("1 OCCU Millwright", facts)), "Nathaniel Ash");

    static string Opening(string sketch)
    {
        int start = sketch.IndexOf("<p class=\"rg-sketch\">", StringComparison.Ordinal);
        return sketch[start..sketch.IndexOf("</p>", start, StringComparison.Ordinal)];
    }

    [Theory]
    [InlineData("1 OCCU Millwright")]
    [InlineData("1 RESI\n2 PLAC Millwright")]
    [InlineData("1 CENS\n2 PLAC Millwright")]
    [InlineData("1 EVEN Millwright\n2 TYPE Military service")]
    [InlineData("1 PROP Millwright")]
    [InlineData("1 TITL Millwright\n2 DATE 1800\n1 TITL Col.")]
    [InlineData("1 WILL\n2 PLAC Millwright\n1 PROB\n2 PLAC Millwright")]
    public void FactsBeyondTheVitalsAndMarriages_AreLeftOutOfTheOpening(string facts) =>
        Assert.DoesNotContain("Millwright", Opening(WithFacts(facts)));

    [Theory]
    [InlineData("1 CHR\n2 DATE 1 MAR 1789", " He was christened 1 March 1789.")]
    [InlineData("1 BAPM\n2 DATE 1 MAR 1789", " He was baptized 1 March 1789.")]
    public void TheSubjectsBaptism_IsTold(string facts, string sentence) =>
        Assert.Contains(sentence, Opening(WithFacts(facts)));

    [Fact]
    public void TheSpousesBaptism_StandsBetweenHerBirthAndDeath()
    {
        string ged = Ged.ReplaceLineEndings("\n").Replace("1 FAMC @F4@",
            "1 CHR\n2 DATE 1 JUL 1794\n1 DEAT\n2 DATE 1870\n1 FAMC @F4@");

        Assert.Contains(", who was born in Andover, New Hampshire, 2 June 1794, was christened 1 July 1794 and died 1870,",
            Opening(Sketch(Generate55(ged), "Nathaniel Ash")));
    }

    [Fact]
    public void ATitleShownWithTheName_IsNotToldAgain_AndKeepsItsCitation()
    {
        string sketch = WithFacts("1 TITL Col.\n2 DATE 1779\n2 SOUR @S1@\n3 PAGE 9");

        Assert.Contains("Col. Nathaniel<sup class=\"gen\">3</sup> Ash</span><sup>", sketch);
        Assert.DoesNotContain("itle Col.", sketch);
        Assert.DoesNotContain("1779", sketch);
        Assert.Contains("Salisbury Town Records, 9.", sketch);
    }

    [Fact]
    public void ASentenceEndingInAnAbbreviation_HasOnePeriod()
    {
        string sketch = WithFacts("1 BAPM\n2 PLAC Boston, Mass.");

        Assert.Contains("Boston, Mass.", sketch);
        Assert.DoesNotContain("Mass..", sketch);
    }

    [Fact]
    public void TheChildren_AreLedInByTheirParents_AndListedWithTheirFactsAbbreviated()
    {
        string sketch = Nathaniel();

        Assert.Contains("<p class=\"rg-lead\">Children of Nathaniel<sup class=\"gen\">3</sup> and Mercy (Whitfield) Ash:</p>", sketch);
        Assert.Contains("<li><span class=\"rg-ord\">i.</span> <span class=\"rg-name\">Levi<sup class=\"gen\">4</sup> Ash</span>," +
                        " b. in Salisbury, N.H., 21 March 1818; d. at sea, 2 Aug. 1842.", sketch);
        Assert.Contains("<li><span class=\"rg-ord\">ii.</span> <span class=\"rg-name\">Susan Ash</span>, b. 11 Sept. 1821.", sketch);
    }

    [Theory]
    [InlineData("1 NAME Mercy //", "Mercy (____) Ash")]
    [InlineData("1 NAME Mercy /Unknown/", "Mercy (____) Ash")]
    [InlineData("1 NAME Mercy /____/", "Mercy (____) Ash")]
    public void AWifeWithNoKnownMaidenName_HasABlankForItInTheChildListHeading(string name, string wife)
    {
        string ged = Ged.ReplaceLineEndings("\n").Replace("1 NAME Mercy /Whitfield/", name);

        Assert.Contains($"Children of Nathaniel<sup class=\"gen\">3</sup> and {wife}:</p>", Sketch(Generate55(ged), "Nathaniel Ash"));
    }

    [Fact]
    public void AChildCarriedForwardOnAPageOfTheirOwn_IsMarkedPlus() =>
        Assert.Contains("<li><span class=\"rg-ord\">+ i.</span> <span class=\"rg-name\">Nathaniel<sup class=\"gen\">3</sup> Ash</span>,",
            Sketch(Generate55(Ged), "Jonathan Ash"));

    [Fact]
    public void TheSketchesNotes_AreItsOwn_UnderNotes()
    {
        string sketch = Nathaniel();

        Assert.Contains("<h3 class=\"sec\" id=\"dsources\">Notes</h3>", sketch);
        Assert.Contains("<li id=\"ds1\" value=\"1\">Salisbury Town Records, 114.", sketch);
        Assert.Contains("<li id=\"ds2\" value=\"2\">Salisbury Town Records, 77.", sketch);
    }

    [Fact]
    public void SeveralMarriages_AreToldFirstAndSecond_AndAMarriageWithNoDateNamesTheSpouseAlone()
    {
        string ged = Ged.ReplaceLineEndings("\n").Replace("1 FAMS @F3@\n0 @I5@", "1 FAMS @F3@\n1 FAMS @F5@\n0 @I5@") + """

            0 @I9@ INDI
            1 NAME Ruth /Gage/
            1 SEX F
            1 FAMS @F5@
            0 @F5@ FAM
            1 HUSB @I4@
            1 WIFE @I9@
            """;

        string sketch = Sketch(Generate55(ged), "Nathaniel Ash");

        Assert.Contains(" He married, first, in Andover, New Hampshire, 28 November 1815,", sketch);
        Assert.Contains(" He married, second, <span class=\"rg-name\">Ruth Gage</span>.", sketch);
    }

    [Fact]
    public void Marriages_AreNumberedByDate_WithUndatedOnesLast_WhateverTheFileOrder()
    {
        string ged = Ged.ReplaceLineEndings("\n").Replace("1 FAMS @F3@\n0 @I5@", "1 FAMS @F3@\n1 FAMS @F5@\n1 FAMS @F6@\n0 @I5@") + """

            0 @I9@ INDI
            1 NAME Ruth /Gage/
            1 SEX F
            1 FAMS @F5@
            0 @I10@ INDI
            1 NAME Delia /Frost/
            1 SEX F
            1 FAMS @F6@
            0 @F5@ FAM
            1 HUSB @I4@
            1 WIFE @I9@
            0 @F6@ FAM
            1 HUSB @I4@
            1 WIFE @I10@
            1 MARR
            2 DATE 4 APR 1810
            """;

        string sketch = Sketch(Generate55(ged), "Nathaniel Ash");

        int first = sketch.IndexOf(" He married, first, 4 April 1810, <span class=\"rg-name\">Delia Frost", StringComparison.Ordinal);
        int second = sketch.IndexOf(" He married, second, in Andover, New Hampshire, 28 November 1815,", StringComparison.Ordinal);
        int third = sketch.IndexOf(" He married, third, <span class=\"rg-name\">Ruth Gage", StringComparison.Ordinal);
        Assert.True(first >= 0 && first < second && second < third);
    }
}
