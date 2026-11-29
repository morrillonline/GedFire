using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN401 and GEN404 (NameCharactersRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class NameCharactersRuleTests
{
    [Fact]
    public void GEN401_EmojiInName_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME John \U0001F600 /Smith/
            0 TRLR
            """.Replace("\\U0001F600", "\U0001F600"));

        var diag = Single(doc, "GEN401");
        Assert.Equal(GedDiagnosticSeverity.Error, diag.Severity);
        Assert.Equal("@I1@", diag.Xref);
    }

    [Fact]
    public void GEN401_DigitInName_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME John3 /Smith/
            0 TRLR
            """);

        var diag = Single(doc, "GEN401");
        Assert.Equal(GedDiagnosticSeverity.Error, diag.Severity);
        Assert.Contains("3", diag.Message);
    }

    [Fact]
    public void GEN401_OtherPunctuationInName_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME John_Q /Smith/
            0 TRLR
            """);

        Single(doc, "GEN401");
    }

    [Fact]
    public void GEN401_DiacriticsHyphenApostropheAndPeriodAreAllowed()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Renée H. O'Brien-Müller /Søren/ Jr.
            0 TRLR
            """);

        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code == "GEN401");
    }

    [Fact]
    public void GEN401_QuestionMark_AdvisesFootnoteAndUnknown()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Polly? /Smith/
            0 TRLR
            """);

        var diag = Single(doc, "GEN401");
        Assert.Contains("put a suspected name in a footnote and use Unknown in the name field", diag.Message);
    }

    [Fact]
    public void GEN401_OtherSymbol_AdvisesUnknownNickAndSuffix()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME John_Q /Smith/
            0 TRLR
            """);

        Assert.Contains("NICK", Single(doc, "GEN401").Message);
    }

    [Fact]
    public void GEN401_OrdinalSuffix_IsNotFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME John /Smith/ 3rd
            0 TRLR
            """);

        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code is "GEN401" or "GEN404");
    }

    [Fact]
    public void GEN404_HyphenRunAsPlaceholder_WarnsToUseUnknown()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Mary /----/
            0 TRLR
            """);

        var diag = Single(doc, "GEN404");
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Contains("Unknown", diag.Message);
        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code == "GEN401");
    }

    [Fact]
    public void GEN404_UnknownPlaceholder_IsNotFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Mary /Unknown/
            0 TRLR
            """);

        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code is "GEN401" or "GEN404");
    }
}
