using GedCore.Validate;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN500 and GEN501 (FindingSupplyRule), driven through <see cref="Validate.Evidence.EvidenceChecker.Check"/>.</summary>
public class FindingSupplyRuleTests
{
    static readonly string Birth = Changeset(Vital("BIRT", "\"date\": \"1850\"", Cite(3, "born 1850")));

    [Fact]
    public void ACitedFindingNotSupplied_IsWarnedByName()
    {
        var diagnostic = Single(Check(Document(), Birth, findings: []), "GEN501");

        Assert.Equal(GedDiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("finding F-1 was not supplied", diagnostic.Message);
    }

    [Fact]
    public void EveryCitedFindingSupplied_ReportsNeither()
    {
        var diagnostics = Check(Document(), Birth, [Finding("F-1", "born 1850")]);

        None(diagnostics, "GEN500");
        None(diagnostics, "GEN501");
    }

    [Fact]
    public void ACitationNamingNoFinding_LimitsTheChecksAtInfo()
    {
        string handWritten = Changeset(Vital("BIRT", "\"date\": \"1850\"", """{ "source": "@S1@", "page": "p. 1", "dataText": "born 1850", "quay": 3 }"""));

        Assert.Equal(GedDiagnosticSeverity.Info, Single(Check(Document(), handWritten), "GEN500").Severity);
    }
}
