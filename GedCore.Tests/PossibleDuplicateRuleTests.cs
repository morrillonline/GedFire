using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN301 (PossibleDuplicateRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class PossibleDuplicateRuleTests
{
    [Fact]
    public void GEN301_MatchingNameAndBirth_IsFlaggedAsPossibleDuplicate()
    {
        var doc = Parse("""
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
            0 TRLR
            """);

        var diag = Single(doc, "GEN301");
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Contains("@I1@", diag.Message);
        Assert.Contains("@I2@", diag.Message);
    }

    [Fact]
    public void GEN301_SexMismatch_IsNotFlaggedDespiteHighNameSimilarity()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME John /Smith/
            1 SEX M
            1 BIRT
            2 DATE 1900
            2 PLAC Boston, Massachusetts
            0 @I2@ INDI
            1 NAME John /Smith/
            1 SEX F
            1 BIRT
            2 DATE 1900
            2 PLAC Boston, Massachusetts
            0 TRLR
            """);

        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code == "GEN301");
    }

    [Fact]
    public void GEN301_NoComparableDataOnEitherSide_IsNotFlagged()
    {
        // Same name, no birth/death/parents/spouse on either side -- the
        // name alone clears the recall gate, but with nothing else to
        // compare it must never reach a "probable duplicate" finding.
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 NAME Charley /Wilson/
            1 SEX M
            0 @I2@ INDI
            1 NAME Charley /Wilson/
            1 SEX M
            0 TRLR
            """);

        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code == "GEN301");
    }
}
