using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN111 (ChildrenMarriageMismatchRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class ChildrenMarriageMismatchRuleTests
{
    [Fact]
    public void GEN111_FamilyNchiZeroWithChildren_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            0 @F1@ FAM
            1 NCHI 0
            1 CHIL @I1@
            0 TRLR
            """);

        var diag = Single(doc, "GEN111");
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Equal("@F1@", diag.Xref);
        Assert.Equal("NCHI", diag.Tag);
    }
}
