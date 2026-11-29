using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN115 (AgeAtDeathRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class AgeAtDeathRuleTests
{
    [Fact]
    public void GEN115_NoDeathRecorded_IsNotFlagged()
    {
        // An unresearched death is not itself a problem -- only a death or
        // burial record whose date, combined with BIRT, implies an
        // implausible age is worth flagging.
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 BIRT
            2 DATE 1800
            0 TRLR
            """);

        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code == "GEN115");
    }

    [Fact]
    public void GEN115_ImplausibleAgeAtDeath_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 BIRT
            2 DATE 1800
            1 DEAT
            2 DATE 1925
            0 TRLR
            """);

        var diag = Single(doc, "GEN115");
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Equal("@I1@", diag.Xref);
        Assert.Equal("DEAT", diag.Tag);
    }

    [Fact]
    public void GEN115_ImplausibleAgeAtBurial_NoDeathRecorded_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 BIRT
            2 DATE 1800
            1 BURI
            2 DATE 1925
            0 TRLR
            """);

        var diag = Single(doc, "GEN115");
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Equal("@I1@", diag.Xref);
        Assert.Equal("BURI", diag.Tag);
    }
}
