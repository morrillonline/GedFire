using GedCore.Validate;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN521 (LeadOnlySupportRule), driven through <see cref="Validate.Evidence.EvidenceChecker.Check"/>.</summary>
public class LeadOnlySupportRuleTests
{
    const string Death = "\"date\": \"3 AUG 1890\"";

    [Fact]
    public void ADeathOnlyQuay0Supports_IsWarned()
    {
        var diagnostics = Check(Document(), Changeset(Vital("DEAT", Death, Cite(0, "died 3 Aug 1890"))));

        Assert.Equal(GedDiagnosticSeverity.Warning, Single(diagnostics, "GEN521").Severity);
    }

    [Fact]
    public void ASecondCitationAtQuay1_ClearsIt() =>
        None(Check(Document(), Changeset(Vital("DEAT", Death, Cite(0, "died 3 Aug 1890") + ", " + Cite(1, "died 3 Aug 1890", page: "p. 2", finding: "F-2")))), "GEN521");

    [Fact]
    public void AChildLinkOnlyQuay0Supports_IsWarned()
    {
        string link = """{ "op": "createOrUpdateChild", "family": "@NewF1@", "child": "@NewI1@", "husb": "@I1@", "familyCitations": [CITE] }"""
            .Replace("CITE", Cite(0, "Mary Smith, daughter of John Smith"));

        var diagnostics = Check(Document(), Changeset(link, people: """{ "xref": "@NewI1@", "name": "Mary /Smith/", "sex": "F" }"""));

        Assert.Contains("createOrUpdateChild link", Single(diagnostics, "GEN521").Message);
    }
}
