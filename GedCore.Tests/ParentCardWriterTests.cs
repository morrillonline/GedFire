using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>ParentCardWriter, reached through <c>SiteGenerator.Generate</c>: a parent's card on a family page.</summary>
public class ParentCardWriterTests
{
    [Fact]
    public void TheCouplesFacts_AreOnTheHusbandsCard_AndTheirNotesAreNot()
    {
        string page = SiteFixtures.FactsPageText;
        string cards = page[page.IndexOf("<div class=\"couple\">")..page.IndexOf("<section class=\"bio\">")];

        Assert.True(cards.IndexOf("<dt>Engagement</dt>") < cards.IndexOf("class=\"role\">Wife<"),
            "the couple's facts are not on the husband's card");
        Assert.DoesNotContain("The couple kept the mill house.", cards);
    }

    [Fact]
    public void AParentsNameCitation_FollowsTheirName_AndTheCardEndsAfterTheFacts()
    {
        string page = FamilyPage(Generate55(
            SiteFixtures.MediaGedWithHusbandLines("2 SOUR @S1@\n2 NOTE Called Jack.\n1 NOTE He kept the ferry.")));

        Assert.Contains("<h2>John Smith<sup><a class=\"fn\" id=\"r1\" href=\"#s1\">[1]</a></sup></h2>", page);
        Assert.Contains("<li id=\"s1\" value=\"1\">Family papers. <a class=\"fn-back\" href=\"#r1\" aria-label=\"Back to the text\">&#8617;</a></li>", page);
        Assert.Contains("</dl>\r\n</div>\r\n<div class=\"person\">\r\n<div class=\"role\">Wife</div>", page);
        Assert.DoesNotContain("Name source", page);
        Assert.True(page.IndexOf("He kept the ferry.") > page.IndexOf("class=\"role\">Wife<"),
            "the husband's note is still on his card");
        Assert.True(page.IndexOf("Called Jack.") > page.IndexOf("class=\"role\">Wife<"),
            "the note on the husband's name is still on his card");
    }

    [Fact]
    public void AParentWithParents_ShowsFatherAndMotherRows()
    {
        var files = Generate55(SiteFixtures.ThreeGenerationGed);

        string page = files.Values.Single(h => h.Contains("<dt>Father</dt>"));

        Assert.Contains("<dt>Father</dt><dd>", page);
        Assert.Contains("Abraham Parent", page);
        Assert.Contains("<dt>Mother</dt><dd>", page);
        Assert.Contains("Sarah Mother", page);
    }

    [Fact]
    public void AWifeWithAnEarlierMarriage_IsNamedWithHerEarlierMarriedName()
    {
        var site = SiteFixtures.FactsSite.Value;

        string hughsPage = site.Values.Single(h => h.Contains("class=\"fam-title\">Hugh Moss"));

        Assert.Contains("<h2>Ruth (Hale) Vale</h2>", hughsPage);
        Assert.Contains("<h2>Hugh Moss</h2>", hughsPage);
    }

    [Fact]
    public void EachCard_NamesItsRole()
    {
        string page = SiteFixtures.FactsPageText;

        Assert.Contains("<div class=\"role\">Husband</div>", page);
        Assert.Contains("<div class=\"role\">Wife</div>", page);
    }
}
