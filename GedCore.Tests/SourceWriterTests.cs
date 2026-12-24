using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>SourceWriter, reached through <c>SiteGenerator.Generate</c>: citations as footnotes, with annotation, commentary and escaping.</summary>
public class SourceWriterTests
{
    [Fact]
    public void ARepeatedSource_IsCitedInFullFirst_AndInShortFormAfter()
    {
        // Both birth and death cite @S1@, a published book.

        string ged = """
            0 @S1@ SOUR
            1 AUTH John Author
            1 TITL Some Book
            1 PUBL New York 1900
            0 @I1@ INDI
            1 NAME Abraham /Test/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800
            2 SOUR @S1@
            3 PAGE 12
            1 DEAT
            2 DATE 5 JAN 1870
            2 SOUR @S1@
            3 PAGE 45
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Mary /Test/
            1 SEX F
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Child /Test/
            1 SEX M
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I3@
            """;

        var files = Generate55(ged);
        string famPage = files.Single(f => !f.Key.StartsWith("index")).Value;

        Assert.Contains(">John Author, <i>Some Book</i> (New York 1900), 12.", famPage);
        Assert.Contains(">John Author, <i>Some Book</i>, 45.", famPage);
        Assert.DoesNotContain("ibid.", famPage);
        Assert.Contains("<h3 class=\"sec\" id=\"sources\">Sources</h3>\r\n<ol class=\"src\">", famPage);
    }

    [Fact]
    public void SeveralPagesOfOneSourceAtOnePoint_DescribeItOnce()
    {
        string ged = """
            0 @S1@ SOUR
            1 AUTH John Author
            1 TITL Some Book
            1 PUBL New York 1900
            0 @S2@ SOUR
            1 TITL Other Book
            0 @I1@ INDI
            1 NAME Abraham /Test/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800
            2 SOUR @S1@
            3 PAGE p. 12
            3 NOTE Indexed twice.
            2 SOUR @S2@
            3 PAGE 7
            2 SOUR @S1@
            3 PAGE p. 45
            2 SOUR @S1@
            3 PAGE p. 45
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Mary /Test/
            1 SEX F
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Child /Test/
            1 SEX M
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I3@
            """;

        string famPage = Generate55(ged).Single(f => !f.Key.StartsWith("index")).Value;

        Assert.Contains(">John Author, <i>Some Book</i> (New York 1900), 12. Indexed twice; 45; Other Book, 7.", famPage);
    }

    [Fact]
    public void CitationCommentary_FollowsTheSourceInItsFootnote()
    {
        string html = AllHtml(Generate70(SiteFixtures.CommentaryGed));

        Assert.Contains(", 40. The clerk wrote the year only.", html);
    }

    [Fact]
    public void CommentaryCitingNoSource_IsAFootnoteOfItsOwn()
    {
        string html = AllHtml(Generate70(SiteFixtures.CommentaryGed));

        Assert.True(Count(html, "His sons disagreed about the month.") > 0, "the commentary is not rendered");
        Assert.DoesNotContain("@VOID@", html);
    }

    [Fact]
    public void ACitationMarkedNoCitation_ShowsOnlyItsOwnAnnotation()
    {
        string ged = """
            0 @S1@ SOUR
            1 AUTH John Author
            1 TITL Some Book
            0 @I1@ INDI
            1 NAME Abraham /Test/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800
            2 SOUR @S1@
            3 DATA
            4 TEXT NOCITATION: TRUE|He kept the ledger
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Mary /Test/
            1 SEX F
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Child /Test/
            1 SEX M
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I3@
            """;

        string page = FamilyPage(Generate55(ged));

        Assert.Contains("<li id=\"s1\" value=\"1\">He kept the ledger <a class=\"fn-back\" href=\"#r1\" aria-label=\"Back to the text\">&#8617;</a></li>", page);
        Assert.DoesNotContain("John Author", page);
        Assert.DoesNotContain("Some Book", page);
    }

    [Fact]
    public void AChildlessCouplesOwnCitation_KeepsItsCommentary() =>
        Assert.Contains("Town Clerk, Town Records, 9. The clerk noted the separation.", SiteFixtures.FactsPage);

    [Fact]
    public void AFootnoteFromASourceNoteThatOmitsTheAuthor_NamesTheAuthor_AndSetsTheCommentaryOffItsExtract() =>
        Assert.Contains("Town Clerk, Town Records, online at https://example.org, 4. Ezra Vale, miller. The clerk spelled it Vail.", SiteFixtures.FactsPage);

    [Fact]
    public void MarkupInAFootnote_IsShownAsTextInEveryPartOfTheCitation()
    {
        string html = AllHtml(Generate70(SiteFixtures.MarkupGed));

        Assert.Contains("Clerk &lt;img src=x onerror=alert(1)&gt;", html);
        Assert.Contains("Register of &lt;illegible&gt; &amp; Sons", html);
        Assert.Contains("&lt;40&gt;", html);
        Assert.Contains("born &lt;script&gt;alert(2)&lt;/script&gt; at home", html);
        Assert.Contains("The clerk wrote &lt;b&gt;the year&lt;/b&gt; only.", html);
        Assert.DoesNotContain("<img", html);
        Assert.DoesNotContain("<illegible>", html);
        Assert.DoesNotContain("<b>the year</b>", html);
    }
}
