using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>ParentCardWriter, reached through <c>SiteGenerator.Generate</c>: a parent's card on a family page.</summary>
public class ParentCardWriterTests
{
    [Fact]
    public void TheCouplesNotes_AreOnTheHusbandsCard_WithTheCouplesFacts()
    {
        string text = SiteFixtures.FactsPageText;

        int note = text.IndexOf("<p class=\"bio-inline\">NOTE: The couple kept the mill house.</p>");

        Assert.True(note > text.IndexOf("class=\"role\">Husband<") && note < text.IndexOf("class=\"role\">Wife<"),
            "the couple's note is not on the husband's card");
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
