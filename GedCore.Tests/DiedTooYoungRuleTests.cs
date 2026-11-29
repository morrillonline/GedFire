using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN114 (DiedTooYoungRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class DiedTooYoungRuleTests
{
    [Fact]
    public void GEN114_DiedYoungWithMarriageRecorded_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 BIRT
            2 DATE 1900
            1 DEAT
            2 DATE 1905
            1 FAMS @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 MARR
            0 TRLR
            """);

        var diag = Single(doc, "GEN114");
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Equal("@I1@", diag.Xref);
    }
}
