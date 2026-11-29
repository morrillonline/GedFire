using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN103 (MarriageAgeRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class MarriageAgeRuleTests
{
    [Fact]
    public void GEN103_MarriageUnderTwelve_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 BIRT
            2 DATE 1990
            0 @I2@ INDI
            1 BIRT
            2 DATE 1970
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 MARR
            2 DATE 1995
            0 TRLR
            """);

        var diag = Single(doc, "GEN103");
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Equal("@F1@", diag.Xref);
    }
}
