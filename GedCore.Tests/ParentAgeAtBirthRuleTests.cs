using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN102 (ParentAgeAtBirthRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class ParentAgeAtBirthRuleTests
{
    [Fact]
    public void GEN102_FatherTooOldAtChildBirth_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 BIRT
            2 DATE 1900
            0 @I2@ INDI
            1 BIRT
            2 DATE 1990
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            0 TRLR
            """);

        var diag = Single(doc, "GEN102");
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Equal("@F1@", diag.Xref);
        Assert.Contains("father", diag.Message);
    }
}
