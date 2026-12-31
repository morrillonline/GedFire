using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN307 (ExtraOneParentFamilyRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class ExtraOneParentFamilyRuleTests
{
    static IReadOnlyList<GedDiagnostic> Findings(string otherFamily, string partner = "", string pedigree = "BIRTH") =>
        [.. PlausibilityChecker.Check(Parse($"""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            0 @I2@ INDI
            1 FAMC @F1@
            2 PEDI {pedigree}
            0 @I3@ INDI
            0 @F1@ FAM
            1 HUSB @I1@
            {partner}
            1 CHIL @I2@
            1 SOUR @VOID@
            2 NOTE The deed names only the father.
            {otherFamily}
            0 TRLR
            """)).Where(d => d.Code == "GEN307")];

    const string Other = "0 @F2@ FAM\n1 HUSB @I1@";

    [Fact]
    public void AParentWithAnotherFamily_IsAnError_ThatCommentaryDoesNotClear()
    {
        var finding = Assert.Single(Findings(Other));

        Assert.Equal((GedDiagnosticSeverity.Error, "@F1@"), (finding.Severity, finding.Xref));
        Assert.Contains("@F2@", finding.Message);
    }

    [Fact]
    public void AParentsOnlyFamilyIsNotFlagged() => Assert.Empty(Findings(""));

    [Fact]
    public void ASecondPartnerSettlesIt() => Assert.Empty(Findings(Other, "1 WIFE @I3@"));

    [Fact]
    public void AnAdoptedChildDoesNotCount() => Assert.Empty(Findings(Other, pedigree: "ADOPTED"));
}
