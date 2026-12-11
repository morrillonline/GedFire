using GedFire.Gen;
using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>
/// MediaRenderer, reached through <c>SiteGenerator.Generate</c>: parent-card portraits, the full-width figures of the
/// biography section, and missing-file, absolute-URL and path-traversal handling.
/// </summary>
public class MediaRendererTests : IDisposable
{
    readonly TempMediaDirs _dirs = new();

    public void Dispose() => _dirs.Dispose();

    SiteGenerator GenerateSite(string gedText, MediaOptions? media = null)
    {
        var gen = new SiteGenerator(Build55(gedText), Template, media);
        gen.Generate(_dirs.OutDir);
        return gen;
    }

    [Fact]
    public void Portrait_RendersFigureWithEncodedAltAndBaseUrlJoinedSrc()
    {
        _dirs.WriteMediaFile("husband.jpg", "jpeg-bytes");
        _dirs.WriteMediaFile("will.pdf", "pdf-bytes");

        var gen = GenerateSite(SiteFixtures.MediaGed, _dirs.Options);

        string html = _dirs.FamilyHtml();
        Assert.Contains("<figure class=\"portrait\">", html);
        Assert.Contains("src=\"media/husband.jpg\"", html);
        Assert.Contains("alt=\"Wedding &amp; family portrait\"", html);
        Assert.Empty(gen.Warnings);
    }

    [Fact]
    public void NonImageFile_PrintsWithItsPersonsBiography_AsALinkNotAnImg()
    {
        _dirs.WriteMediaFile("husband.jpg", "jpeg-bytes");
        _dirs.WriteMediaFile("will.pdf", "pdf-bytes");

        GenerateSite(SiteFixtures.MediaGed, _dirs.Options);

        string html = _dirs.FamilyHtml();
        Assert.Contains("<h3>John Smith</h3>\r\n<figure class=\"bio-media\"><a href=\"media/will.pdf\">Last will</a>", html);
        Assert.DoesNotContain("<img src=\"media/will.pdf\"", html);
    }

    [Fact]
    public void AnImageNotMarkedAPortrait_PrintsInTheBiography_FullWidthUnlessTheBrowserFindsItTall_AndNotOnTheCard()
    {
        _dirs.WriteMediaFile("husband.jpg", "jpeg-bytes");

        GenerateSite(SiteFixtures.MediaGed.Replace("3 MEDI _PORTRAIT", "3 MEDI map"), _dirs.Options);

        string html = _dirs.FamilyHtml();
        Assert.DoesNotContain("class=\"portrait\"", html);
        Assert.Contains("<figure class=\"bio-media\"><img src=\"media/husband.jpg\" alt=\"Wedding &amp; family portrait\"" +
                        " onload=\"if(this.naturalHeight>=this.naturalWidth)this.parentNode.classList.add('tall')\">" +
                        "<figcaption>Wedding &amp; family portrait</figcaption></figure>", html);
        Assert.Contains("figure.bio-media img{display:block;width:100%;height:auto}", html);
        Assert.Contains("figure.bio-media.tall{width:60%;min-width:min(100%,20em);margin-left:auto;margin-right:auto}", html);
    }

    [Fact]
    public void AMediaTitleWithAQuote_StaysInsideTheAltAttribute()
    {
        GenerateSite(SiteFixtures.MediaGed
            .Replace("1 TITL Wedding & family portrait", "1 TITL x\" onload=\"alert(2)")
            .Replace("1 FILE husband.jpg", "1 FILE https://example.invalid/portrait.jpg"));

        string html = _dirs.FamilyHtml();
        Assert.Contains("alt=\"x&quot; onload=&quot;alert(2)\"", html);
        Assert.DoesNotContain("onload=\"alert(2)\"", html);
    }

    [Fact]
    public void SharedMediaObject_LinkedFromBothSpousesAndFam_PrintsOnce()
    {
        // A couple photo is typically linked from both spouses (and here the
        // FAM too): three links, one figure, with the first partner who links it.
        const string ged = """
            0 @M1@ OBJE
            1 TITL His portrait
            1 FILE him.jpg
            2 FORM image/jpeg
            3 MEDI _PORTRAIT
            0 @M2@ OBJE
            1 TITL Couple photo
            1 FILE couple.jpg
            2 FORM image/jpeg
            0 @I1@ INDI
            1 NAME John /Smith/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1850
            1 OBJE @M1@
            1 OBJE @M2@
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Jane /Doe/
            1 SEX F
            1 OBJE @M2@
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Mary /Smith/
            1 SEX F
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I3@
            1 OBJE @M2@
            """;
        _dirs.WriteMediaFile("him.jpg", "jpeg-bytes");
        _dirs.WriteMediaFile("couple.jpg", "jpeg-bytes");

        GenerateSite(ged, _dirs.Options);

        string html = _dirs.FamilyHtml();
        Assert.Equal(1, Count(html, "src=\"media/couple.jpg\""));
        Assert.Contains("<h3>John Smith</h3>\r\n<figure class=\"bio-media\"><img src=\"media/couple.jpg\"", html);
        Assert.DoesNotContain("<h3>Jane Doe</h3>", html);
        Assert.Contains("<figure class=\"portrait\"><img src=\"media/him.jpg\"", html);
    }

    [Fact]
    public void MissingMediaFile_WarnsAndOmitsFigure_GenerationStillSucceeds()
    {
        // husband.jpg deliberately never written to the media dir; will.pdf is.
        _dirs.WriteMediaFile("will.pdf", "pdf-bytes");

        var gen = GenerateSite(SiteFixtures.MediaGed, _dirs.Options);

        string html = _dirs.FamilyHtml();
        Assert.DoesNotContain("class=\"portrait\"", html);
        Assert.DoesNotContain("husband.jpg", html);
        Assert.Contains(gen.Warnings, w => w.Contains("@M1@") && w.Contains("husband.jpg"));
    }

    [Fact]
    public void AbsoluteUrlPayload_UsedVerbatim_NothingStaged()
    {
        const string ged = """
            0 @M1@ OBJE
            1 FILE https://example.org/husband.jpg
            2 FORM image/jpeg
            0 @I1@ INDI
            1 NAME John /Smith/
            1 SEX M
            1 OBJE @M1@
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Jane /Doe/
            1 SEX F
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Mary /Smith/
            1 SEX F
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I3@
            """;

        var gen = GenerateSite(ged, _dirs.Options);

        string html = _dirs.FamilyHtml();
        Assert.Contains("src=\"https://example.org/husband.jpg\"", html);
        Assert.Empty(gen.Warnings);
        Assert.False(Directory.Exists(Path.Combine(_dirs.OutDir, "media")));
    }

    [Fact]
    public void NoMediaDirConfigured_TreatsRelativePathAsUnresolvable_NoThrow()
    {
        var gen = GenerateSite(SiteFixtures.MediaGed); // MediaOptions.None

        string html = _dirs.FamilyHtml();
        Assert.DoesNotContain("class=\"portrait\"", html);
        Assert.Contains(gen.Warnings, w => w.Contains("no --media-dir"));
    }

    [Fact]
    public void PathTraversalPayload_RejectedLikeMissing_NotStaged()
    {
        const string ged = """
            0 @M1@ OBJE
            1 FILE ../outside.jpg
            2 FORM image/jpeg
            0 @I1@ INDI
            1 NAME John /Smith/
            1 SEX M
            1 OBJE @M1@
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Jane /Doe/
            1 SEX F
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Mary /Smith/
            1 SEX F
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I3@
            """;

        var gen = GenerateSite(ged, _dirs.Options);

        string html = _dirs.FamilyHtml();
        Assert.DoesNotContain("class=\"portrait\"", html);
        Assert.Contains(gen.Warnings, w => w.Contains("escapes --media-dir"));
        Assert.False(Directory.Exists(Path.Combine(_dirs.OutDir, "media")));
    }

    [Fact]
    public void LivingSpouse_ContributesNoMediaToFamilyPage()
    {
        _dirs.WriteMediaFile("husband.jpg", "jpeg-bytes");

        // Husband born recently, no death-class fact -> plausibly living.
        const string ged = """
            0 @M1@ OBJE
            1 FILE husband.jpg
            2 FORM image/jpeg
            0 @I1@ INDI
            1 NAME John /Smith/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1990
            1 OBJE @M1@
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Jane /Doe/
            1 SEX F
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Mary /Smith/
            1 SEX F
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I3@
            1 OBJE @M1@
            """;

        var model = Build55(ged);
        PrivacyFilter.Apply(model, currentYear: 2026);
        new SiteGenerator(model, Template, _dirs.Options).Generate(_dirs.OutDir);

        string html = _dirs.FamilyHtml();
        Assert.DoesNotContain("class=\"portrait\"", html);
        Assert.DoesNotContain("class=\"bio-media\"", html);
    }
}
