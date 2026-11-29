using GedFire.Gen;
using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>
/// <see cref="SiteGenerator"/>: which pages a run writes, how family pages are named and how individuals and
/// families resolve to them.
/// </summary>
public class SiteGeneratorTests
{
    [Fact]
    public void FamilyPage_FileExists()
    {
        Assert.Contains(SiteFixtures.ExampleFamilyFile, SiteFixtures.ExampleSite.Value.Keys);
    }

    [Fact]
    public void IndexPage_FileExists()
    {
        Assert.Contains("index0.html", SiteFixtures.ExampleSite.Value.Keys);
    }

    [Fact]
    public void Generate_CreatesTheOutputDirectory()
    {
        string root = Directory.CreateTempSubdirectory("gedfire-site-tests-").FullName;
        try
        {
            string outDir = Path.Combine(root, "site", "out");

            new SiteGenerator(Build55(SiteFixtures.MultiMarriageGed), Template).Generate(outDir);

            Assert.True(File.Exists(Path.Combine(outDir, "index.html")));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void AChildlessCouple_GetsNoFamilyPage_OnlyTheIndexPagesAreWritten()
    {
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

        Assert.Equal(2, files.Count);
        Assert.Contains("index.html", files.Keys);
        Assert.Contains("index0.html", files.Keys);
    }

    [Fact]
    public void ThePageName_UsesTheBurialYearWhenThereIsNoDeath()
    {
        Assert.Contains("SmithJohn-1810-1880.html", Generate55(SiteFixtures.BurialGed).Keys);
    }

    [Fact]
    public void MultipleChildProducingMarriages_ProduceSeparatePages()
    {
        string ged = """
            0 @I1@ INDI
            1 NAME Henry /Brown/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800
            1 DEAT
            2 DATE 1 JAN 1875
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
        var famPages = files.Where(IsFamilyPage).ToList();

        // Two family pages: one per child-producing marriage
        Assert.Equal(2, famPages.Count);

        // Each page names Henry and the respective wife
        bool hasAlicePage = famPages.Any(f => f.Value.Contains("Alice"));
        bool hasBettyPage = famPages.Any(f => f.Value.Contains("Betty"));
        Assert.True(hasAlicePage, "Expected a page for the Henry + Alice marriage");
        Assert.True(hasBettyPage, "Expected a page for the Henry + Betty marriage");

        // The two pages have different file names
        Assert.NotEqual(famPages[0].Key, famPages[1].Key);
    }

    [Fact]
    public void SameNamedHusbands_GetDeduplicatedUrls()
    {
        // Two distinct individuals with identical names and birth/death years,
        // each with a single child-producing marriage (secondary=null for both),
        // so GetFamilyUrl produces the same base pagename — the second must get
        // a letter suffix (e.g. "JohnSmith-1800-1875A.html").
        string ged = """
            0 @I1@ INDI
            1 NAME John /Smith/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800
            1 DEAT
            2 DATE 1 JAN 1875
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME John /Smith/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1800
            1 DEAT
            2 DATE 1 JAN 1875
            1 FAMS @F2@
            0 @I3@ INDI
            1 NAME Mary /A/
            1 SEX F
            1 FAMS @F1@
            0 @I4@ INDI
            1 NAME Anne /B/
            1 SEX F
            1 FAMS @F2@
            0 @I5@ INDI
            1 NAME Child1 /Smith/
            1 SEX M
            1 FAMC @F1@
            0 @I6@ INDI
            1 NAME Child2 /Smith/
            1 SEX M
            1 FAMC @F2@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I3@
            1 CHIL @I5@
            0 @F2@ FAM
            1 HUSB @I2@
            1 WIFE @I4@
            1 CHIL @I6@
            """;

        var files = Generate55(ged);
        var famFiles = files.Keys.Where(k => !k.StartsWith("index")).ToList();

        Assert.Equal(2, famFiles.Count);
        // One is the base URL, the other has a letter suffix — they differ
        Assert.NotEqual(famFiles[0], famFiles[1]);
        // Both start with the same root name
        string root = famFiles.Min()!;
        Assert.True(famFiles.Any(f => f != root && f.StartsWith(root[..^5])),
            $"Expected one URL to be a de-duplicated variant of '{root}'");
    }

    [Fact]
    public void AFamilyWithOnlyAMother_HasAPageAnchoredOnHer_AndNoDanglingLinks()
    {
        // F1 has children but no HUSB: its page is anchored on Wilma, with her card and her child's.
        string ged = """
            0 @I1@ INDI
            1 NAME Wilma /Stone/
            1 SEX F
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Kid /Stone/
            1 SEX M
            1 FAMC @F1@
            0 @F1@ FAM
            1 WIFE @I1@
            1 CHIL @I2@
            1 RESI Quarry Road
            """;

        var files = Generate55(ged);
        string page = Assert.Single(files, f => !f.Key.StartsWith("index")).Value;

        Assert.Contains("class=\"role\">Wife<", page);
        Assert.Contains("Kid Stone", page);
        Assert.Contains("<dt>Resided</dt><dd>Quarry Road</dd>", page);
        Assert.Contains("\">Wilma Stone</a>", files["index0.html"]);
        AssertNoDanglingLinks(files);
    }

    [Fact]
    public void IndividualUrl_ChildWithoutOwnFamily_IsParentsPage()
    {
        var model = Build55(SiteFixtures.MultiMarriageGed);
        var gen   = new SiteGenerator(model, Template);

        var clara = model.Individuals["@I5@"];
        var famF2 = model.Families["@F2@"];
        Assert.Equal(gen.GetFamilyUrl(famF2), gen.GetIndividualUrl(clara));
    }

    [Fact]
    public void IndividualUrl_PersonWithChildProducingMarriage_IsThatFamilyPage()
    {
        var model = Build55(SiteFixtures.MultiMarriageGed);
        var gen   = new SiteGenerator(model, Template);

        var henry = model.Individuals["@I1@"];
        var famF1 = model.Families["@F1@"];
        Assert.Equal(gen.GetFamilyUrl(famF1), gen.GetIndividualUrl(henry));
    }

    [Fact]
    public void FamilyUrl_MultiMarriageHusband_EncodesWifeInSecondUrl()
    {
        var model = Build55(SiteFixtures.MultiMarriageGed);
        var gen   = new SiteGenerator(model, Template);

        string url1 = gen.GetFamilyUrl(model.Families["@F1@"]);
        string url2 = gen.GetFamilyUrl(model.Families["@F2@"]);

        Assert.NotEqual(url1, url2);
        Assert.StartsWith("BrownHenry-1800-1875", url1);
        Assert.Contains("GreenAlice", url1);
        Assert.Contains("WhiteBetty", url2);
    }

    [Fact]
    public void FamilyUrl_IsStableAcrossRepeatedCalls()
    {
        var model = Build55(SiteFixtures.MultiMarriageGed);
        var gen   = new SiteGenerator(model, Template);

        var fam = model.Families["@F1@"];
        Assert.Equal(gen.GetFamilyUrl(fam), gen.GetFamilyUrl(fam));
    }
}
