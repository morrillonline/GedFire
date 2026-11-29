using System.Text.RegularExpressions;
using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>Html, reached through <c>SiteGenerator.Generate</c>: text and attribute values are escaped on the generated pages.</summary>
public class HtmlTests
{
    [Fact]
    public void ANameWithMarkupCharacters_IsEscapedInTheBody()
    {
        string ged = """
            0 @I1@ INDI
            1 NAME Tom & Jerry /Smith/
            1 SEX M
            1 BIRT
            2 PLAC Salem <MA>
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

        Assert.Contains("<h2>Tom &amp; Jerry Smith</h2>", page);
        Assert.Contains("Salem &lt;MA&gt;", page);
        Assert.DoesNotContain("<MA>", page);
    }

    [Fact]
    public void Hrefs_AreAttributeEscaped()
    {
        // "A&B" survives MakePageName (only listed characters are stripped),
        // so Thomas's page URL contains '&' — every href pointing at it must
        // escape it as &amp;.
        string ged = """
            0 @I1@ INDI
            1 NAME Abraham /Smith/
            1 SEX M
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Sarah /Smith/
            1 SEX F
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Thomas A&B /Smith/
            1 SEX M
            1 FAMC @F1@
            1 FAMS @F2@
            0 @I4@ INDI
            1 NAME Mary /Jones/
            1 SEX F
            1 FAMS @F2@
            0 @I5@ INDI
            1 NAME Robert /Smith/
            1 SEX M
            1 FAMC @F2@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I3@
            0 @F2@ FAM
            1 HUSB @I3@
            1 WIFE @I4@
            1 CHIL @I5@
            """;

        var files = Generate55(ged);

        var rawAmpInHref = new Regex("href=\"[^\"]*&(?!amp;)");
        foreach (var (name, html) in files)
            Assert.False(rawAmpInHref.IsMatch(html),
                $"{name} contains an unescaped '&' inside an href attribute");

        // Sanity: the escaped form actually occurs somewhere.
        Assert.Contains(files.Values, h => h.Contains("A&amp;B"));
    }
}
