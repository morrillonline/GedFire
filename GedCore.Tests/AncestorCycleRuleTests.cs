using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN302 (AncestorCycleRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class AncestorCycleRuleTests
{
    [Fact]
    public void GEN302_AncestorCycle_IsFlaggedAsError()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 FAMC @F1@
            0 @I2@ INDI
            1 FAMC @F2@
            0 @F1@ FAM
            1 HUSB @I2@
            0 @F2@ FAM
            1 HUSB @I1@
            0 TRLR
            """);

        var diag = Single(doc, "GEN302");
        Assert.Equal(GedDiagnosticSeverity.Error, diag.Severity);
    }
}
