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
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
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
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Equal("@F1@", diag.Xref);
        Assert.Contains("@I1@", diag.Message);
    }
}
