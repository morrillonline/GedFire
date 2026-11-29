using System.Text;
using GedFire.Gen;
using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>IndexPageWriter, reached through <c>SiteGenerator.Generate</c>: the paged Index of Names and the index of its pages.</summary>
public class IndexPageWriterTests
{
    static string ExampleIndexHtml => SiteFixtures.ExampleSite.Value["index0.html"];

    static string ManyNamesGed(int count)
    {
        var ged = new StringBuilder();
        for (int i = 1; i <= count; i++)
            ged.Append($"0 @I{i}@ INDI\n1 NAME Pat /Name{i:D3}/\n1 SEX M\n");
        return ged.ToString();
    }

    [Fact]
    public void IndexPage_HasIdxTitle()
    {
        Assert.Contains("class=\"idx-title\"", ExampleIndexHtml);
        Assert.Contains("Index of Names", ExampleIndexHtml);
    }

    [Fact]
    public void IndexPage_HasIndexTable()
    {
        Assert.Contains("class=\"index\"", ExampleIndexHtml);
        Assert.Contains("<thead>", ExampleIndexHtml);
        Assert.Contains("<tbody>", ExampleIndexHtml);
    }

    [Fact]
    public void IndexPage_SinglePageHasNoPagination()
    {
        Assert.DoesNotContain("class=\"pager\"", ExampleIndexHtml);
    }

    [Fact]
    public void IndexPage_RowsHaveNameLinks()
    {
        // Each row should have an anchor with class="nm"
        Assert.Contains("class=\"nm\"", ExampleIndexHtml);
    }

    [Fact]
    public void IndexPage_NoOldTableMarkup()
    {
        Assert.DoesNotContain("class='footnoteRef'", ExampleIndexHtml);
        Assert.DoesNotContain("<pre>", ExampleIndexHtml);
    }

    [Fact]
    public void ManyNames_AreSplitIntoPages_EachWithAPagerToItsNeighbour()
    {
        var files = Generate55(ManyNamesGed(201));

        string first = files["index0.html"];
        string second = files["index1.html"];
        Assert.Contains("<b>200</b> names on this page", first);
        Assert.Contains("<span class=\"where\">Page 1 of 2</span><a href=\"index1.html\">Next →</a>", first);
        Assert.DoesNotContain("Previous", first);
        Assert.Contains("<b>1</b> names on this page", second);
        Assert.Contains("<a href=\"index0.html\">← Previous</a><span class=\"where\">Page 2 of 2</span>", second);
        Assert.DoesNotContain("Next", second);
    }

    [Fact]
    public void TheIndexOfIndexes_ListsEachPageByItsFirstAndLastName()
    {
        var files = Generate55(ManyNamesGed(201));

        string index = files["index.html"];

        Assert.Contains("<li><a href=\"index0.html\">Name001,P - Name200,P</a></li>", index);
        Assert.Contains("<li><a href=\"index1.html\">Name201,P - Name201,P</a></li>", index);
    }

    [Fact]
    public void TheIndexOfNames_UsesTheBurialYearWhenThereIsNoDeath()
    {
        string index = Generate55(SiteFixtures.BurialGed)["index0.html"];

        Assert.Contains("data-label=\"Died\">1880</td>", index);
        Assert.Contains("data-label=\"Died\">1930</td>", index);
        Assert.Contains("data-label=\"Place(s)\" class=\"sub\">Massachusetts", index);
    }

    [Fact]
    public void IndexRow_MultipleChildProducingMarriages_NameIsSpanNotAnchor()
    {
        // Henry has two child-producing marriages, so no single family page
        // can own the link from his name.
        string ged = """
            0 @I1@ INDI
            1 NAME Henry /Brown/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800
            1 FAMS @F1@
            1 FAMS @F2@
            0 @I2@ INDI
            1 NAME Alice /Green/
            1 SEX F
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Betty /White/
            1 SEX F
            1 FAMS @F2@
            0 @I4@ INDI
            1 NAME ChildA /Brown/
            1 SEX M
            1 FAMC @F1@
            0 @I5@ INDI
            1 NAME ChildB /Brown/
            1 SEX M
            1 FAMC @F2@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I4@
            0 @F2@ FAM
            1 HUSB @I1@
            1 WIFE @I3@
            1 CHIL @I5@
            """;

        var files = Generate55(ged);
        string indexPage = files["index0.html"];

        // Henry's name must appear as a <span class="nm"> (not a link)
        Assert.Contains("<span class=\"nm\">Henry Brown</span>", indexPage);
        // Other individuals with one marriage correctly get anchor tags, so we can
        // only assert that Henry's name itself is not wrapped in an anchor.
        Assert.DoesNotContain(">Henry Brown</a>", indexPage);
    }

    [Fact]
    public void IndexRow_MultiMarriagePerson_SpousesLinkToTheirFamilyPages()
    {
        var model = Build55(SiteFixtures.MultiMarriageGed);
        var gen   = new SiteGenerator(model, Template);
        string urlF1 = gen.GetFamilyUrl(model.Families["@F1@"]);
        string urlF2 = gen.GetFamilyUrl(model.Families["@F2@"]);

        var files = Generate(Build55(SiteFixtures.MultiMarriageGed));
        string index = files["index0.html"];

        // Henry's name is a plain span (no single page to link to)…
        Assert.Contains("<span class=\"nm\">Henry Brown</span>", index);
        // …and each spouse links to that marriage's family page.
        Assert.Contains($"<a href=\"{urlF1}\">Alice</a>", index);
        Assert.Contains($"<a href=\"{urlF2}\">Betty</a>", index);
    }

    [Fact]
    public void IndexRow_SingleMarriagePerson_SpouseColumnStaysPlainText()
    {
        var files = Generate55(SiteFixtures.MultiMarriageGed);
        string index = files["index0.html"];

        // Alice has one family page — her name links, her spouse cell is text.
        Assert.Contains("\">Alice Green</a>", index);
        Assert.DoesNotContain(">Henry</a></td>", index);
    }

    [Fact]
    public void IndexRow_ChildlessCoupleWithNoParents_HasNoDanglingLink()
    {
        // GetFamilyUrl mints "StoneJohn-x-x.html" for the childless couple,
        // but no page is written — the wife's index row used to link to it.
        string ged = """
            0 @I1@ INDI
            1 NAME John /Stone/
            1 SEX M
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Freda /Glass/
            1 SEX F
            1 FAMS @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            """;

        var files = Generate55(ged);

        Assert.Contains("Freda", files["index0.html"]);
        AssertNoDanglingLinks(files);
    }
}
