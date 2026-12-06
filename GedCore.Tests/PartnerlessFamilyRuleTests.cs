using GedCore.Validate.Evidence;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN604 (PartnerlessFamilyRule), driven through <see cref="EvidenceChecker.Check"/>.</summary>
public class PartnerlessFamilyRuleTests
{
    static IReadOnlyList<Validate.GedDiagnostic> NewFamily(string partners) =>
        Check(Document(), Changeset($$"""{ "op": "createOrUpdateChild", "family": "@NewF1@", "child": "@I1@"{{partners}}, "familyCitations": [{{Cite(2, "John, son of Mary")}}] }"""),
            [Finding("F-1", "John, son of Mary")]);

    [Fact]
    public void ANewFamilyWithNoPartner_IsWarned() => Single(NewFamily(""), "GEN604");

    [Fact]
    public void ANewFamilyWithAPartner_IsNotWarned()
    {
        var diagnostics = Check(Document(records: "0 @I2@ INDI\n1 NAME Mary /Jones/\n1 SEX F"),
            Changeset($$"""{ "op": "createOrUpdateChild", "family": "@NewF1@", "child": "@I1@", "wife": "@I2@", "familyCitations": [{{Cite(2, "John, son of Mary")}}] }"""),
            [Finding("F-1", "John, son of Mary")]);

        None(diagnostics, "GEN604");
    }
}
