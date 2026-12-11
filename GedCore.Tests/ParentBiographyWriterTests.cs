using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>ParentBiographyWriter, reached through <c>SiteGenerator.Generate</c>: the prose about the parents below the couple cards.</summary>
public class ParentBiographyWriterTests
{
    const string HusbandNote = "1 NOTE Asa was a cooper.\n2 CONT\n2 CONT By 1880 he kept bees.\n2 SOUR @S1@\n";
    const string WifeNote = "1 NOTE Dora kept the accounts.\n";

    sealed record Prose(string Husband = "", string Wife = "", string Family = "", string HusbandName = "");

    // Ned is childless, so his card is his only record and carries his note.
    static string Page(Prose prose) => FamilyPage(Generate55(
        "0 @S1@ SOUR\n1 TITL Town book\n0 @S2@ SOUR\n1 TITL Church book\n"
        + "0 @I1@ INDI\n1 NAME Asa /Thorne/\n" + prose.HusbandName + "1 SEX M\n" + prose.Husband + "1 FAMS @F1@\n"
        + "0 @I2@ INDI\n1 NAME Dora /Pell/\n1 SEX F\n" + prose.Wife + "1 FAMS @F1@\n"
        + "0 @I3@ INDI\n1 NAME Ned /Thorne/\n1 SEX M\n1 NOTE Ned went to sea.\n1 FAMC @F1@\n"
        + "0 @F1@ FAM\n1 HUSB @I1@\n1 WIFE @I2@\n" + prose.Family + "1 CHIL @I3@\n"));

    static string Section(string page) =>
        page[page.IndexOf("<section class=\"bio\">")..(page.IndexOf("</section>") + "</section>".Length)];

    [Fact]
    public void TheParentsNotes_AreOneSectionBetweenTheCoupleCardsAndTheChildren_EachUnderTheParentsName()
    {
        string page = Page(new(Husband: HusbandNote, Wife: WifeNote));

        Assert.Contains(
            "</div>\r\n</div>\r\n"
            + "<section class=\"bio\">\r\n"
            + "<h3>Asa Thorne</h3>\r\n"
            + "<p>Asa was a cooper.</p>\r\n"
            + "<p>By 1880 he kept bees.<sup><a class=\"fn\" id=\"r1\" href=\"#s1\">1</a></sup></p>\r\n"
            + "<h3>Dora Pell</h3>\r\n"
            + "<p>NOTE: Dora kept the accounts.</p>\r\n"
            + "</section>\r\n"
            + "<section class=\"fam-children\">",
            page);
    }

    [Fact]
    public void EachNotesFootnotes_CloseThatNote_NotTheWholeBiography()
    {
        string page = Page(new(Husband: "1 NOTE Asa was a cooper.\n2 SOUR @S1@\n1 NOTE He kept bees.\n2 SOUR @S2@\n"));

        Assert.Contains(
            "<h3>Asa Thorne</h3>\r\n"
            + "<p>Asa was a cooper.<sup><a class=\"fn\" id=\"r1\" href=\"#s1\">1</a></sup></p>\r\n"
            + "<p>He kept bees.<sup><a class=\"fn\" id=\"r2\" href=\"#s2\">2</a></sup></p>\r\n",
            page);
    }

    [Fact]
    public void ANoteOnAParentsName_FollowsTheirNotes_InParagraphs_WithAllItsFootnotes()
    {
        string page = Page(new(
            Husband: HusbandNote,
            HusbandName: "2 NOTE He was a Friend.\n3 CONT\n3 CONT Friends kept few records.\n3 SOUR @S1@\n3 SOUR @S2@\n"));

        Assert.Contains(
            "<p>By 1880 he kept bees.<sup><a class=\"fn\" id=\"r1\" href=\"#s1\">1</a></sup></p>\r\n"
            + "<p>He was a Friend.</p>\r\n"
            + "<p>Friends kept few records.<sup><a class=\"fn\" id=\"r2\" href=\"#s2\">2</a></sup></p>\r\n"
            + "</section>",
            page);
        Assert.Contains("<li id=\"s2\" value=\"2\">Town book; Church book. <a class=\"fn-back\" href=\"#r2\" aria-label=\"Back to the text\">&#8617;</a></li>", page);
    }

    [Fact]
    public void AParentWhoseOnlyProseIsANoteOnTheirName_HasAPartInTheSection()
    {
        string page = Page(new(HusbandName: "2 NOTE He was a Friend.\n"));

        Assert.Equal("<section class=\"bio\">\r\n<h3>Asa Thorne</h3>\r\n<p>He was a Friend.</p>\r\n</section>", Section(page));
    }

    [Fact]
    public void TheCouplesNotes_OpenTheSection_UnderTheCouplesName()
    {
        string page = Page(new(Husband: HusbandNote, Family: "1 NOTE They kept the inn.\n"));

        Assert.StartsWith(
            "<section class=\"bio\">\r\n<h3>Asa Thorne and Dora Pell</h3>\r\n<p>NOTE: They kept the inn.</p>\r\n<h3>Asa Thorne</h3>",
            Section(page));
    }

    [Fact]
    public void AParentWithNoProse_IsLeftOutOfTheSection()
    {
        string page = Page(new(Wife: WifeNote));

        Assert.Contains("<section class=\"bio\">\r\n<h3>Dora Pell</h3>", page);
        Assert.DoesNotContain("<h3>Asa Thorne</h3>", page);
    }

    [Fact]
    public void ACoupleWithNoProse_GetsNoSection_AndAChildsNoteStaysOnTheChildsCard()
    {
        string page = Page(new(HusbandName: "2 SOUR @S1@\n"));

        Assert.DoesNotContain("<section class=\"bio\">", page);
        Assert.Contains("</dl>\r\n<p class=\"bio-inline\">NOTE: Ned went to sea.</p>\r\n</div>", page);
    }

    // ---- media ----

    const string Maps =
        "0 @M1@ OBJE\n1 FILE https://example.org/lots-1635.jpg\n2 FORM image/jpeg\n2 TITL Cambridge lot plan, 1635\n"
        + "0 @M2@ OBJE\n1 FILE https://example.org/lots-1639.jpg\n2 FORM image/jpeg\n2 TITL Salisbury house lots, 1639\n"
        + "0 @M3@ OBJE\n1 FILE https://example.org/asa.jpg\n2 FORM image/jpeg\n3 MEDI _PORTRAIT\n";

    static string Figure(string file, string title) =>
        $"<figure class=\"bio-media\"><img src=\"https://example.org/{file}\" alt=\"{title}\"{MarkTall}><figcaption>{title}</figcaption></figure>\r\n";

    const string MarkTall = " onload=\"if(this.naturalHeight>=this.naturalWidth)this.parentNode.classList.add('tall')\"";

    static string MediaPage(Prose prose) => FamilyPage(Generate55(Maps
        + "0 @I1@ INDI\n1 NAME Asa /Thorne/\n1 SEX M\n" + prose.Husband + "1 FAMS @F1@\n"
        + "0 @I2@ INDI\n1 NAME Dora /Pell/\n1 SEX F\n" + prose.Wife + "1 FAMS @F1@\n"
        + "0 @I3@ INDI\n1 NAME Ned /Thorne/\n1 SEX M\n1 FAMC @F1@\n"
        + "0 @F1@ FAM\n1 HUSB @I1@\n1 WIFE @I2@\n" + prose.Family + "1 CHIL @I3@\n"));

    [Fact]
    public void APersonsMedia_FollowTheirBiography_AndTheFamilysFollowTheCouplesBiographies()
    {
        string page = MediaPage(new(Husband: "1 NOTE Asa was a cooper.\n1 OBJE @M1@\n", Wife: WifeNote, Family: "1 OBJE @M2@\n"));

        Assert.Equal(
            "<section class=\"bio\">\r\n"
            + "<h3>Asa Thorne</h3>\r\n<p>NOTE: Asa was a cooper.</p>\r\n" + Figure("lots-1635.jpg", "Cambridge lot plan, 1635")
            + "<h3>Dora Pell</h3>\r\n<p>NOTE: Dora kept the accounts.</p>\r\n"
            + "<h3>Asa Thorne and Dora Pell</h3>\r\n" + Figure("lots-1639.jpg", "Salisbury house lots, 1639")
            + "</section>",
            Section(page));
        Assert.Contains("figure.bio-media figcaption{font-size:.9em;margin-top:.4em}</style>\r\n<section class=\"bio\">", page);
    }

    [Fact]
    public void APersonWhoseOnlyBiographyIsMedia_HasAPart_AndAMarkedPortraitStaysOnTheCard()
    {
        string page = MediaPage(new(Husband: "1 OBJE @M3@\n1 OBJE @M1@\n"));

        Assert.Equal("<section class=\"bio\">\r\n<h3>Asa Thorne</h3>\r\n" + Figure("lots-1635.jpg", "Cambridge lot plan, 1635") + "</section>", Section(page));
        Assert.Contains("<figure class=\"portrait\"><img src=\"https://example.org/asa.jpg\" alt=\"Photograph\">", page);
    }

    [Fact]
    public void TheFamilysMedia_FollowTheCouplesNotes_UnderTheirHeading()
    {
        string page = MediaPage(new(Family: "1 NOTE They kept the inn.\n1 OBJE @M2@\n"));

        Assert.Equal(
            "<section class=\"bio\">\r\n<h3>Asa Thorne and Dora Pell</h3>\r\n<p>NOTE: They kept the inn.</p>\r\n"
            + Figure("lots-1639.jpg", "Salisbury house lots, 1639") + "</section>",
            Section(page));
    }

    [Fact]
    public void ABiographyWithoutMedia_WritesNoMediaStyle() =>
        Assert.DoesNotContain("figure.bio-media", Page(new(Husband: HusbandNote)));
}
