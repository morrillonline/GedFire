using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN402 (MissingSexRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class MissingSexRuleTests
{
    [Fact]
    public void GEN402_MissingSex_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME No /Sex/
            0 TRLR
            """);

        var diag = Single(doc, "GEN402");
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Equal("@I1@", diag.Xref);
    }

    [Fact]
    public void GEN402_ExplicitUndeterminedSex_IsNotFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Undetermined /Sex/
            1 SEX U
            0 TRLR
            """);

        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code == "GEN402");
    }
}
