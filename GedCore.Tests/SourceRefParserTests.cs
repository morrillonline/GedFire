using GedCore.Ged55;
using GedFire.Gen;

namespace GedCore.Tests;

/// <summary>Reads citations (SOUR substructures) into <see cref="GedSourceRef"/>s, driven through <see cref="ModelBuilder.Build"/>.</summary>
public class SourceRefParserTests
{
    static GedSourceRef Citation(string citationLines) =>
        Assert.Single(ModelBuilder.Build(Ged55Parser.Parse($"""
            0 @S1@ SOUR
            1 TITL Parish register
            0 @I1@ INDI
            1 BIRT
            {citationLines}
            """)).Individuals["@I1@"].Birth!.Sources);

    [Fact]
    public void APageAndQuality_AreRead()
    {
        var citation = Citation("""
            2 SOUR @S1@
            3 PAGE p. 12
            3 QUAY 2
            """);

        Assert.Equal(("p. 12", 2), (citation.Page, citation.Quay));
    }

    [Theory]
    [InlineData("3 QUAY 4")]
    [InlineData("3 QUAY -1")]
    [InlineData("3 QUAY high")]
    [InlineData("3 PAGE p. 1")]
    public void AQualityOutsideZeroToThree_OrAbsent_IsNone(string line)
    {
        var citation = Citation($"2 SOUR @S1@\n{line}");

        Assert.Null(citation.Quay);
    }

    [Fact]
    public void AnnotationText_IsReadWithItsFtmDirectives()
    {
        var citation = Citation("""
            2 SOUR @S1@
            3 DATA
            4 TEXT INLINE:TRUE|SHORTCITATION:Reg|NOCITATION:TRUE|Born at home.
            """);

        Assert.Equal("Born at home.", citation.DataText);
        Assert.True(citation.IsNote);
        Assert.True(citation.NoCitation);
        Assert.Equal("Reg", citation.ShortCitation);
    }

    [Fact]
    public void AnnotationText_WithoutDirectives_IsKeptAsWritten()
    {
        var citation = Citation("""
            2 SOUR @S1@
            3 DATA
            4 TEXT Born at home.
            """);

        Assert.Equal("Born at home.", citation.DataText);
        Assert.False(citation.IsNote);
        Assert.False(citation.NoCitation);
        Assert.Equal("", citation.ShortCitation);
    }

    [Fact]
    public void ACitationsNote_IsTheAuthorsCommentary()
    {
        var citation = Citation("""
            2 SOUR @S1@
            3 NOTE  Hand is hard to read. 
            """);

        Assert.Equal("Hand is hard to read.", citation.Commentary);
        Assert.False(citation.CommentaryOnly);
    }

    [Fact]
    public void AVoidSource_CitesNothing_AndOnlyItsCommentaryPrints()
    {
        var citation = Citation("""
            2 SOUR @VOID@
            3 NOTE Family tradition only.
            """);

        Assert.Null(citation.GlobalSource);
        Assert.True(citation.CommentaryOnly);
        Assert.True(citation.NoCitation);
        Assert.Equal("Family tradition only.", citation.Commentary);
    }
}
