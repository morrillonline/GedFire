using System.Text;
using GedFire.Gen;
using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>SitePageWriter, reached through <c>SiteGenerator.Generate</c>: the template is filled and the page written as UTF-8 without a BOM.</summary>
public class SitePageWriterTests
{
    const string FullTemplate =
        "<html><head><title><insert title></title><insert stylesheet></head><body><insert body></body></html>";

    static byte[] WrittenIndexBytes(string personName)
    {
        string ged = $"""
            0 @I1@ INDI
            1 NAME {personName}
            1 SEX F
            """;
        string dir = Directory.CreateTempSubdirectory("gedfire-site-tests-").FullName;
        try
        {
            new SiteGenerator(Build55(ged), FullTemplate).Generate(dir);
            return File.ReadAllBytes(Path.Combine(dir, "index0.html"));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void ThePlaceholders_AreReplacedByTheTitleAndTheBody()
    {
        string html = Encoding.UTF8.GetString(WrittenIndexBytes("Zoe /Ash/"));

        Assert.Contains("<title>Index: Ash,Z - Ash,Z</title>", html);
        Assert.Contains("<h1 class=\"idx-title\">Index of Names</h1>", html);
        Assert.DoesNotContain("<insert", html);
    }

    [Fact]
    public void TheTitle_IsEscaped()
    {
        string html = Encoding.UTF8.GetString(WrittenIndexBytes("Zoe /A&B/"));

        Assert.Contains("<title>Index: A&amp;B,Z - A&amp;B,Z</title>", html);
    }

    [Fact]
    public void ThePage_IsWrittenAsUtf8WithoutAByteOrderMark()
    {
        byte[] bytes = WrittenIndexBytes("Zoe /Ålund/");

        Assert.False(bytes is [0xEF, 0xBB, 0xBF, ..], "the page starts with a byte-order mark");
        Assert.Contains("Index: Ålund,Z", Encoding.UTF8.GetString(bytes));
    }
}
