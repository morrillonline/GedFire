using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN306 (DisconnectedIndividualRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class DisconnectedIndividualRuleTests
{
    [Fact]
    public void GEN306_DisconnectedIndividual_IsFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Lonely /Person/
            0 TRLR
            """);

        var diag = Single(doc, "GEN306");
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Equal("@I1@", diag.Xref);
    }
}
