using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>The <see cref="PlausibilityChecker.Check"/> runner: ordering, scope, cancellation and a clean document.</summary>
public class PlausibilityCheckerTests
{
    private const string TwoDuplicatePairs = """
        0 HEAD
        1 GEDC
        2 VERS 7.0
        0 @I1@ INDI
        1 NAME John /Smith/
        1 BIRT
        2 DATE 1900
        2 PLAC Boston, Massachusetts
        0 @I2@ INDI
        1 NAME John /Smith/
        1 BIRT
        2 DATE 1900
        2 PLAC Boston, Massachusetts
        0 @I3@ INDI
        1 NAME Mary /Jones/
        1 BIRT
        2 DATE 1850
        2 PLAC Albany, New York
        0 @I4@ INDI
        1 NAME Mary /Jones/
        1 BIRT
        2 DATE 1850
        2 PLAC Albany, New York
        0 TRLR
        """;

    [Fact]
    public void CleanOrdinaryFamily_IsNotFlagged()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Robert /Anderson/
            1 SEX M
            1 BIRT
            2 DATE 1 JAN 1950
            1 FAMS @F1@
            0 @I2@ INDI
            1 NAME Mary /Baker/
            1 SEX F
            1 BIRT
            2 DATE 3 MAR 1952
            1 FAMS @F1@
            0 @I3@ INDI
            1 NAME Susan /Anderson/
            1 SEX F
            1 BIRT
            2 DATE 10 JUN 1975
            1 FAMC @F1@
            0 @F1@ FAM
            1 HUSB @I1@
            1 WIFE @I2@
            1 CHIL @I3@
            1 MARR
            2 DATE 15 JUN 1974
            0 TRLR
            """);

        Assert.Empty(PlausibilityChecker.Check(doc));
    }

    [Fact]
    public void Findings_AreSortedBySeverityThenCode_NotByRuleRegistrationOrder()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME John3 /Smith/
            0 @I2@ INDI
            1 NAME Baby /Carver/
            0 @I3@ INDI
            1 NAME Mary /----/
            0 TRLR
            """);

        var diagnostics = PlausibilityChecker.Check(doc);

        Assert.Equal(
            new[] { "GEN401", "GEN306", "GEN402", "GEN404", "GEN406" },
            diagnostics.Select(d => d.Code).Distinct().ToList());
        Assert.Equal(
            diagnostics.OrderBy(d => d.Severity).ThenBy(d => d.Code, StringComparer.Ordinal).Select(d => d.Code),
            diagnostics.Select(d => d.Code));
        Assert.Equal(GedDiagnosticSeverity.Error, diagnostics[0].Severity);
        Assert.Equal(GedDiagnosticSeverity.Info, diagnostics[^1].Severity);
    }

    [Fact]
    public void DuplicateCheckScope_RestrictsGen301ToPairsWithAMemberInScope()
    {
        var doc = Parse(TwoDuplicatePairs);

        var scoped = PlausibilityChecker.Check(doc, new HashSet<string> { "@I3@" })
            .Where(d => d.Code == "GEN301").ToList();

        var finding = Assert.Single(scoped);
        Assert.Contains("@I3@", finding.Message);
        Assert.Contains("@I4@", finding.Message);
    }

    [Fact]
    public void NullDuplicateCheckScope_SweepsTheWholeDocument()
    {
        var doc = Parse(TwoDuplicatePairs);

        var findings = PlausibilityChecker.Check(doc, null).Where(d => d.Code == "GEN301").ToList();

        Assert.Equal(2, findings.Count);
    }

    [Fact]
    public void CancelledToken_ThrowsOperationCanceledException()
    {
        var doc = Parse(TwoDuplicatePairs);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => PlausibilityChecker.Check(doc, null, cts.Token));
    }
}
