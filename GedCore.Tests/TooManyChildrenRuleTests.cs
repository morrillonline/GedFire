using GedCore.Validate;
using static GedCore.Tests.PlausibilityTestDocuments;

namespace GedCore.Tests;

/// <summary>GEN303 (TooManyChildrenRule), driven through <see cref="PlausibilityChecker.Check"/>.</summary>
public class TooManyChildrenRuleTests
{
    [Fact]
    public void GEN303_TooManyChildren_IsFlagged()
    {
        var lines = new List<string> {
            "0 HEAD", "1 GEDC", "2 VERS 7.0",
            "0 @M1@ INDI", "1 SEX F", "1 FAMS @F1@",
        };
        var famLines = new List<string> { "0 @F1@ FAM", "1 WIFE @M1@" };
        for (int i = 1; i <= 13; i++)
        {
            lines.Add($"0 @C{i}@ INDI");
            lines.Add($"1 FAMC @F1@");
            famLines.Add($"1 CHIL @C{i}@");
        }
        lines.AddRange(famLines);
        lines.Add("0 TRLR");

        var diag = Single(Parse(string.Join("\n", lines)), "GEN303");
        Assert.Equal(GedDiagnosticSeverity.Warning, diag.Severity);
        Assert.Equal("@M1@", diag.Xref);
    }
}
