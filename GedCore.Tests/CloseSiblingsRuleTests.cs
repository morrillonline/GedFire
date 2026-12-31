using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN106 (CloseSiblingsRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class CloseSiblingsRuleTests
{
    static IReadOnlyList<GedDiagnostic> Births(string first, string second, string pedigree = "BIRTH", string commentary = "") =>
        [.. PlausibilityChecker.Check(Parse($"""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 FAMS @F1@
            0 @I2@ INDI
            1 BIRT
            2 DATE {first}
            1 FAMC @F1@
            0 @I3@ INDI
            1 BIRT
            2 DATE {second}
            {commentary}
            1 FAMC @F1@
            2 PEDI {pedigree}
            0 @F1@ FAM
            1 WIFE @I1@
            1 CHIL @I2@
            1 CHIL @I3@
            0 TRLR
            """)).Where(d => d.Code == "GEN106")];

    [Theory]
    [InlineData("1 JAN 1800", "1 AUG 1800")]
    [InlineData("1 JAN 1800", "3 JAN 1800")]
    [InlineData("JAN 1800", "MAY 1800")]
    public void BirthsUnderEightMonthsApart_AreAnError(string first, string second) =>
        Assert.Equal(GedDiagnosticSeverity.Error, Assert.Single(Births(first, second)).Severity);

    [Theory]
    [InlineData("1 JAN 1800", "2 JAN 1800")]
    [InlineData("1 JAN 1800", "1 SEP 1800")]
    [InlineData("1800", "1800")]
    public void TwinsEightMonthsOrDatesThatAllowItAreNotFlagged(string first, string second) =>
        Assert.Empty(Births(first, second));

    [Fact]
    public void AnAdoptedChildIsNotJudged() => Assert.Empty(Births("1 JAN 1800", "1 MAR 1800", "ADOPTED"));

    [Fact]
    public void CommentaryMakesItInfo() => Assert.Equal(GedDiagnosticSeverity.Info, Assert.Single(
        Births("1 JAN 1800", "1 MAR 1800", commentary: "2 SOUR @VOID@\n3 NOTE Born early.")).Severity);
}
