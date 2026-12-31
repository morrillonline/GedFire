using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN309 (RepeatedPersonRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class RepeatedPersonRuleTests
{
    static IReadOnlyList<GedDiagnostic> Siblings(string first, string second, string born = "1801") =>
        [.. PlausibilityChecker.Check(Parse($"""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            0 @I2@ INDI
            1 NAME {first}
            1 SEX M
            1 BIRT
            2 DATE 1801
            0 @I3@ INDI
            1 NAME {second}
            1 SEX M
            1 BIRT
            2 DATE {born}
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            1 CHIL @I3@
            0 TRLR
            """)).Where(d => d.Code == "GEN309")];

    [Theory]
    [InlineData("Seth /Ash/", "Seth /Ash/")]
    [InlineData("Jeremiah /Ash/", "Jerry /Ash/")]
    public void NearSameSiblingsBornTogether_AreAWarning(string first, string second) =>
        Assert.Equal(GedDiagnosticSeverity.Warning, Assert.Single(Siblings(first, second)).Severity);

    [Theory]
    [InlineData("Seth /Ash/", "Abel /Ash/", "1801")]
    [InlineData("Seth /Ash/", "Seth /Ash/", "1805")]
    public void DifferentPeopleAreNotFlagged(string first, string second, string born) =>
        Assert.Empty(Siblings(first, second, born));
}
