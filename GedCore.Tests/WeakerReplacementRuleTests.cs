using GedCore.Validate;
using static GedCore.Tests.EvidenceTestRun;

namespace GedCore.Tests;

/// <summary>GEN551 (WeakerReplacementRule), driven through <see cref="Validate.Evidence.EvidenceChecker.Check"/>.</summary>
public class WeakerReplacementRuleTests
{
    static IReadOnlyList<GedDiagnostic> Replace(int quay) =>
        Check(Document(UnexplainedReplacementRuleTests.HeldDeath),
            Changeset(Vital("DEAT", "\"date\": \"14 AUG 1890\"", Cite(quay, "died 14 Aug 1890"), "\"replacedCitations\": \"drop\"")),
            [Finding("F-1", "died 14 Aug 1890")]);

    [Fact]
    public void ALowerGradeReplacingAHigher_IsWarned() =>
        Assert.Contains("a QUAY 1 record replaces a value cited at QUAY 3", Single(Replace(1), "GEN551").Message);

    [Fact]
    public void AnEqualGrade_IsNotWarned() => None(Replace(3), "GEN551");
}
