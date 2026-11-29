using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>FamilyPageWriter, reached through <c>SiteGenerator.Generate</c>: the layout of one family's page.</summary>
public class FamilyPageWriterTests
{
    static string ExampleFamilyHtml => SiteFixtures.ExampleSite.Value[SiteFixtures.ExampleFamilyFile];

    [Fact]
    public void FamilyPage_HasFamTitle()
    {
        Assert.Contains("class=\"fam-title\"", ExampleFamilyHtml);
        Assert.Contains("Joseph \"John\" de Allen", ExampleFamilyHtml);
        Assert.Contains("Maiden Name", ExampleFamilyHtml);
        Assert.DoesNotContain("Immigrant Name", ExampleFamilyHtml);
        Assert.DoesNotContain("Professional Name", ExampleFamilyHtml);
    }

    [Fact]
    public void FamilyPage_HasCoupleCards()
    {
        Assert.Contains("class=\"couple\"", ExampleFamilyHtml);
        // Two person cards
        Assert.Equal(2, Count(ExampleFamilyHtml, "class=\"person\""));
        // Husband / Wife role labels
        Assert.Contains("Husband", ExampleFamilyHtml);
        Assert.Contains("Wife", ExampleFamilyHtml);
    }

    [Fact]
    public void FamilyPage_HasFactsLists()
    {
        Assert.Contains("dl class=\"facts\"", ExampleFamilyHtml);
        Assert.Contains("<dt>", ExampleFamilyHtml);
        Assert.Contains("<dd>", ExampleFamilyHtml);
    }

    [Fact]
    public void FamilyPage_HasChildren()
    {
        Assert.Contains("class=\"fam-children\"", ExampleFamilyHtml);
        Assert.Contains("class=\"children\"", ExampleFamilyHtml);
        Assert.Contains("class=\"child\"", ExampleFamilyHtml);
        Assert.Equal(1, Count(ExampleFamilyHtml, "class=\"child\""));
    }

    [Fact]
    public void FamilyPage_HasBreadcrumb()
    {
        Assert.Contains("class=\"crumb\"", ExampleFamilyHtml);
        Assert.Contains("index.html", ExampleFamilyHtml); // crumb back-link
    }

    [Fact]
    public void FamilyPage_NoOldTableMarkup()
    {
        // Confirm the old table-based format is gone
        Assert.DoesNotContain("class='footnoteRef'", ExampleFamilyHtml);
        Assert.DoesNotContain("<B>CHILDREN</B>", ExampleFamilyHtml);
        Assert.DoesNotContain("<HR NOSHADE", ExampleFamilyHtml);
        Assert.DoesNotContain("class=\"tdLabel\"", ExampleFamilyHtml);
    }

    [Fact]
    public void FamilyWithNoWife_GeneratesHusbandCardOnly()
    {
        string ged = """
            0 @I1@ INDI
            1 NAME John /Smith/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Jane /Smith/
            1 SEX F
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            """;

        var files = Generate55(ged);
        var famPage = files.Single(f => !f.Key.StartsWith("index")).Value;

        // Exactly one person card — the husband
        Assert.Equal(1, Count(famPage, "class=\"person\""));
        // No Wife role label
        Assert.DoesNotContain("class=\"role\">Wife<", famPage);
        // Husband role present
        Assert.Contains("class=\"role\">Husband<", famPage);
        // Abraham's name
        Assert.Contains("John Smith", famPage);
    }

    [Fact]
    public void TheBreadcrumb_NamesTheIndexTheSurnameAndTheAnchor()
    {
        string ged = """
            0 @I1@ INDI
            1 NAME John /Smith/
            1 SEX M
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Jane /Smith/
            1 SEX F
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            """;

        string page = FamilyPage(Generate55(ged));

        Assert.Contains("<nav class=\"crumb\"><a href=\"index.html\">Index of Names</a> &nbsp;›&nbsp; Smith &nbsp;›&nbsp; John Smith</nav>", page);
    }

    [Fact]
    public void AFamilysOwnCitation_IsAFootnoteOnItsPage_WithItsCommentary()
    {
        string html = AllHtml(Generate70(SiteFixtures.CommentaryGed));

        Assert.Contains(", 52. The banns name him Watkin.", html);
    }
}
