using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN101 (CanonicalEventOrderRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class CanonicalEventOrderRuleTests
{
    [Fact]
    public void GEN101_DeathBeforeBirth_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 BIRT
            2 DATE 1980
            1 DEAT
            2 DATE 1970
            0 TRLR
            """);

        var diag = Single(doc, "GEN101");
        Assert.Equal(GedDiagnosticSeverity.Error, diag.Severity);
        Assert.Equal("@I1@", diag.Xref);
        Assert.Equal("DEAT", diag.Tag);
    }

    [Fact]
    public void GEN101_JudgesTheFirstBirthAndDeath_NotALaterOne()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 BIRT
            2 DATE 1801
            1 BIRT
            2 DATE 1980
            1 DEAT
            2 DATE 1870
            1 DEAT
            2 DATE 1790
            0 TRLR
            """);

        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code == "GEN101");
    }

    [Fact]
    public void GEN101_MarriageAfterSpouseDeath_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 BIRT
            2 DATE 1900
            1 DEAT
            2 DATE 1930
            0 @I2@ INDI
            1 BIRT
            2 DATE 1900
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 MARR
            2 DATE 1950
            0 TRLR
            """);

        var diag = Single(doc, "GEN101");
        Assert.Equal(GedDiagnosticSeverity.Error, diag.Severity);
        Assert.Equal("@F1@", diag.Xref);
        Assert.Contains("@I1@", diag.Message);
    }

    static string Person(string birth, string death) =>
        $"0 HEAD\n1 GEDC\n2 VERS 7.0\n0 @I1@ INDI\n1 BIRT\n2 DATE {birth}\n1 DEAT\n2 DATE {death}\n0 TRLR\n";

    [Theory]
    [InlineData("BEF 1800", "1790")]
    [InlineData("ABT 1800", "1799")]
    [InlineData("1800", "MAR 1800")]
    public void GEN101_DatesThatCouldOverlap_AreNotFlagged(string birth, string death) =>
        Assert.DoesNotContain(PlausibilityChecker.Check(Parse(Person(birth, death))), d => d.Code == "GEN101");

    [Fact]
    public void GEN101_ADayOutOfOrder_IsFlagged() =>
        Assert.Equal("DEAT", Single(Parse(Person("2 MAR 1800", "1 MAR 1800")), "GEN101").Tag);

    [Fact]
    public void GEN101_CommentaryOnACitation_MakesItInfo()
    {
        var doc = Parse(Person("1980", "1970\n2 SOUR @VOID@\n3 NOTE The stone and the register disagree."));

        Assert.Equal(GedDiagnosticSeverity.Info, Single(doc, "GEN101").Severity);
    }
}
