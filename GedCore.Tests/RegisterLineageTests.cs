using static GedCore.Tests.SiteTestSupport;

namespace GedCore.Tests;

/// <summary>RegisterLineage, reached through <c>SiteGenerator.Generate</c>: a sketch's generation and ancestry line.</summary>
public class RegisterLineageTests
{
    static string Heading(string ged, string title)
    {
        string sketch = RegisterWriterTests.Sketch(Generate55(ged), title);
        int start = sketch.IndexOf("<p class=\"rg-sketch\">", StringComparison.Ordinal);
        return sketch[start..sketch.IndexOf(" was born", start, StringComparison.Ordinal)];
    }

    [Fact]
    public void TheLine_RunsUpThroughTheFather_GivenNamesWithTheirGenerations() =>
        Assert.EndsWith("Ash</span> (Jonathan<sup class=\"gen\">2</sup>, John<sup class=\"gen\">1</sup>)",
            Heading(RegisterWriterTests.Ged, "Nathaniel Ash"));

    [Fact]
    public void TheEarliestAncestorKnown_IsGenerationOne_WithNoLine()
    {
        string ged = RegisterWriterTests.Ged.ReplaceLineEndings("\n").Replace("1 FAMC @F2@\n", "");

        Assert.EndsWith("<span class=\"rg-name\">Nathaniel<sup class=\"gen\">1</sup> Ash</span>", Heading(ged, "Nathaniel Ash"));
    }

    [Fact]
    public void AncestorsOfOneName_ShareItWithARangeOfGenerations()
    {
        string ged = RegisterWriterTests.Ged.ReplaceLineEndings("\n").Replace("1 NAME John /Ash/", "1 NAME Jonathan /Ash/");

        Assert.EndsWith("(Jonathan<sup class=\"gen\">2–1</sup>)", Heading(ged, "Nathaniel Ash"));
    }

    [Fact]
    public void ALineThroughAMother_NamesHerSurname()
    {
        string ged = RegisterWriterTests.Ged.ReplaceLineEndings("\n").Replace("1 HUSB @I2@\n1 WIFE @I3@", "1 WIFE @I3@");

        Assert.EndsWith("(Ann Hale<sup class=\"gen\">1</sup>)", Heading(ged, "Nathaniel Ash"));
    }
}
