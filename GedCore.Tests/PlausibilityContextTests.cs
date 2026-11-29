using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>
/// PlausibilityContext's record lookups, observed through <see cref="PlausibilityChecker.Check"/>:
/// rules that follow links ignore @VOID@ pointers, dangling xrefs and pointers to the wrong record type.
/// </summary>
public class PlausibilityContextTests
{
    [Fact]
    public void VoidPointerSpouse_IsNotResolvedAsAParent()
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
            1 HUSB @VOID@
            1 WIFE @I1@
            1 CHIL @I2@
            0 TRLR
            """);

        var diag = Assert.Single(PlausibilityChecker.Check(doc), d => d.Code == "GEN102");
        Assert.Contains("mother", diag.Message);
        Assert.DoesNotContain("@VOID@", diag.Message);
    }

    [Fact]
    public void VoidPointerFamilyLink_IsNotResolvedAsAFamily()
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
            1 FAMS @VOID@
            0 TRLR
            """);

        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code == "GEN114");
    }

    [Fact]
    public void DanglingFamilyLink_IsIgnored()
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
            1 FAMS @F9@
            0 TRLR
            """);

        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code is "GEN101" or "GEN114");
    }

    [Fact]
    public void DanglingSpouseLink_IsIgnored()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 BIRT
            2 DATE 1990
            0 @F1@ FAM
            1 HUSB @I9@
            1 WIFE @I1@
            1 MARR
            2 DATE 2010
            0 TRLR
            """);

        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code is "GEN103" or "GEN104");
    }

    [Fact]
    public void SpouseLinkToAFamilyRecord_IsNotResolvedAsAnIndividual()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 BIRT
            2 DATE 1990
            0 @F1@ FAM
            1 HUSB @F2@
            1 WIFE @I1@
            0 @F2@ FAM
            1 BIRT
            2 DATE 1900
            0 TRLR
            """);

        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code == "GEN104");
    }

    [Fact]
    public void FamilyLinkToAnIndividualRecord_IsNotResolvedAsAFamily()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            1 BIRT
            2 DATE 1900
            1 FAMS @I2@
            0 @I2@ INDI
            1 MARR
            2 DATE 1850
            0 TRLR
            """);

        Assert.DoesNotContain(PlausibilityChecker.Check(doc), d => d.Code == "GEN101");
    }

    [Fact]
    public void OnlyIndividualRecords_AreVisitedAsPeople()
    {
        var doc = Parse("""
            0 HEAD
            1 GEDC
            2 VERS 7.0
            0 @I1@ INDI
            0 @F1@ FAM
            0 @S1@ SOUR
            1 TITL Parish register
            0 TRLR
            """);

        var diagnostics = PlausibilityChecker.Check(doc);

        Assert.Equal("@I1@", Assert.Single(diagnostics, d => d.Code == "GEN402").Xref);
        Assert.Equal("@I1@", Assert.Single(diagnostics, d => d.Code == "GEN306").Xref);
    }
}
