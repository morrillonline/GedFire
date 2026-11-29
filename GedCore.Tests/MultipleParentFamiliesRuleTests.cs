using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN304 (MultipleParentFamiliesRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class MultipleParentFamiliesRuleTests
{
    [Fact]
    public void GEN304_MultipleParentFamilies_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 FAMC @F1@
            1 FAMC @F2@
            0 @F1@ FAM
            0 @F2@ FAM
            0 TRLR
            """);

        var diag = Single(doc, "GEN304");
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Equal("@I1@", diag.Xref);
    }
}
