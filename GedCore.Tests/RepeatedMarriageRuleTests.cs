using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN308 (RepeatedMarriageRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class RepeatedMarriageRuleTests
{
    static IReadOnlyList<GedDiagnostic> Findings(string husband, string wife, string date) =>
        [.. PlausibilityChecker.Check(Parse($"""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME John /Ash/
            0 @I2@ INDI
            1 NAME Mary /Cole/
            0 @I3@ INDI
            1 NAME John /Ash/
            0 @I4@ INDI
            1 NAME Polly /Cole/
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 MARR
            2 DATE 4 MAY 1820
            0 @F2@ FAM
            1 HUSB {husband}
            1 WIFE {wife}
            1 MARR
            2 DATE {date}
            0 TRLR
            """)).Where(d => d.Code == "GEN308")];

    [Theory]
    [InlineData("@I1@", "@I2@", "1830")]
    [InlineData("@I3@", "@I4@", "4 MAY 1820")]
    public void OneMarriageEnteredTwice_IsAWarning(string husband, string wife, string date) =>
        Assert.Equal(GedDiagnosticSeverity.Warning, Assert.Single(Findings(husband, wife, date)).Severity);

    [Theory]
    [InlineData("@I3@", "@I4@", "5 MAY 1820")]
    [InlineData("@I1@", "@I4@", "1830")]
    public void DifferentMarriagesAreNotFlagged(string husband, string wife, string date) =>
        Assert.Empty(Findings(husband, wife, date));
}
