using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>PersonLinks, reached through <c>SiteGenerator.Generate</c>: names that link to a person's own page, unless it is the current one.</summary>
public class PersonLinksTests
{
    [Fact]
    public void AParentsParents_AreLinkedToTheirOwnPage()
    {
        var files = Generate55(SiteFixtures.ThreeGenerationGed);
        string thomasPage = files.Values.Single(h => h.Contains("<dt>Father</dt>"));

        Assert.Matches("<dt>Father</dt><dd><a href=\"[^\"]+\">Abraham Parent</a></dd>", thomasPage);
        Assert.Matches("<dt>Mother</dt><dd><a href=\"[^\"]+\">Sarah Mother</a></dd>", thomasPage);
    }

    [Fact]
    public void ASpouseWhosePageIsTheCurrentOne_IsNotLinked()
    {
        // Ann has no parents and no children, so the only page she appears on is her husband Tom's parents' page.
        string ged = """
            0 @I1@ INDI
            1 NAME Ned /Hill/
            1 SEX M
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Tom /Hill/
            1 SEX M
            1 FAMC @F1@
            1 FAMS @F2@
            0 @I3@ INDI
            1 NAME Ann /Pike/
            1 SEX F
            1 FAMS @F2@
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            0 @F2@ FAM
            1 HUSB @I2@
            1 WIFE @I3@
            """;

        string page = FamilyPage(Generate55(ged));

        Assert.Contains("<p class=\"marr\">Ann Pike</p>", page);
    }

    [Fact]
    public void ASpouseWithAPageOfTheirOwn_IsLinkedFromAnotherPage()
    {
        string text = SiteFixtures.FactsPageText;

        Assert.Matches("<a href=\"[^\"]+\">Bea Ward</a>", text);
    }
}
