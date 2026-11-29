using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN305 (ManySpousesRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class ManySpousesRuleTests
{
    [Fact]
    public void GEN305_ManySpouses_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 FAMS @F1@
            1 FAMS @F2@
            1 FAMS @F3@
            1 FAMS @F4@
            0 @I2@ INDI
            0 @I3@ INDI
            0 @I4@ INDI
            0 @I5@ INDI
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            0 @F2@ FAM
            1 HUSB @I1@
            1 WIFE @I3@
            0 @F3@ FAM
            1 HUSB @I1@
            1 WIFE @I4@
            0 @F4@ FAM
            1 HUSB @I1@
            1 WIFE @I5@
            0 TRLR
            """);

        var diag = Single(doc, "GEN305");
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Equal("@I1@", diag.Xref);
    }
}
